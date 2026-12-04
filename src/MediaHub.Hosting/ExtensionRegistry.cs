using MediaHub.Extensibility;
using MediaHub.Application.Contracts;
using System.Collections.Concurrent;
namespace MediaHub.Hosting;

public enum ExtensionPhase { Registered,Starting,Active,Stopping,Stopped,Faulted,RestartRequired }
public sealed record LifecycleStatus(string Id,ExtensionPhase Phase,long Generation);

public sealed class ExtensionRegistry : IDisposable {
    sealed class Entry(ExtensionManifest manifest,IExtension instance,ExtensionBuilder builder,IExtensionState state){
        public ExtensionManifest Manifest {get;}=manifest;
        public IExtension Instance {get;}=instance;
        public ExtensionBuilder Builder {get;}=builder;
        public IExtensionState StateStore {get;}=state;
        public volatile ExtensionPhase Phase=ExtensionPhase.Registered;
        public long Generation;
        public CapabilityScope? Scope;
    }
    readonly Dictionary<string,Entry> entries=new(StringComparer.Ordinal);
    readonly ConcurrentDictionary<string,string> failures=new(StringComparer.Ordinal);
    readonly HashSet<string> disabled=new(StringComparer.Ordinal);
    readonly HashSet<string> active=new(StringComparer.Ordinal);
    readonly Func<string,IExtensionState> stateFactory;
    readonly Func<string,IReadOnlyList<Grant>> grantFactory;
    readonly SemaphoreSlim transition=new(1,1);
    readonly CancellationTokenSource lifetime=new();
    readonly TimeSpan deadline;
    bool managed,disposed;
    public event Action? Changed;
    public event Action<string,Exception>? OperationalError;
    public ExtensionRegistry(Func<string,IExtensionState>? stateFactory=null,TimeSpan? deadline=null,Func<string,IReadOnlyList<Grant>>? grantFactory=null){
        this.stateFactory=stateFactory??(_=>new MemoryExtensionState());this.deadline=deadline??TimeSpan.FromSeconds(10);
        this.grantFactory=grantFactory??(_=>[]);
        if(this.deadline<=TimeSpan.Zero||this.deadline>TimeSpan.FromSeconds(10))throw new ArgumentOutOfRangeException(nameof(deadline));
    }
    public bool RestartRequired=>entries.Values.Any(e=>e.Phase==ExtensionPhase.RestartRequired);
    public IReadOnlyList<LifecycleStatus> Lifecycle=>entries.Select(e=>new LifecycleStatus(e.Key,e.Value.Phase,e.Value.Generation)).ToArray();
    public IManagedCapabilityScope Scope(string id)=>entries.TryGetValue(id,out var e)&&e.Phase==ExtensionPhase.Active&&e.Scope!=null?e.Scope:throw new InvalidOperationException("Extension is not active");
    public long Generation(string id)=>entries.TryGetValue(id,out var e)?e.Generation:0;
    public bool IsCurrent(string id,long generation)=>entries.TryGetValue(id,out var e)&&e.Phase==ExtensionPhase.Active&&e.Generation==generation;
    void CreateScope(string id,Entry entry){
        var generation=++entry.Generation;
        entry.Scope=new(id,generation,()=>entry.Generation==generation&&entry.Phase is ExtensionPhase.Starting or ExtensionPhase.Active,entry.StateStore,lifetime.Token,error=>OperationalError?.Invoke(id,error),grantFactory(id));
    }
    public void Register(ExtensionManifest manifest,IExtension extension){
        ObjectDisposedException.ThrowIf(disposed,this);ValidateManifest(manifest);
        if(managed)throw new InvalidOperationException("Register before starting the lifecycle host");
        if(entries.ContainsKey(manifest.Id))throw new InvalidOperationException("Duplicate extension: "+manifest.Id);
        var builder=new ExtensionBuilder(manifest.Id);extension.Register(builder);
        bool Declared(string id)=>id.StartsWith(manifest.Id+":",StringComparison.Ordinal)||manifest.Dependencies.Any(d=>id.StartsWith(d+":",StringComparison.Ordinal));
        if(builder.Pages.Any(p=>!Declared(p.SectionId))||builder.Navigation.Any(n=>!Declared(n.SectionId)||!Declared(n.PageId)))throw new InvalidDataException("Contribution target requires a declared dependency");
        entries.Add(manifest.Id,new(manifest,extension,builder,stateFactory(manifest.Id)));RecomputeLegacy();
    }
    public static void ValidateManifest(ExtensionManifest manifest){
        if(string.IsNullOrWhiteSpace(manifest.Id)||!System.Text.RegularExpressions.Regex.IsMatch(manifest.Id,@"^[a-z][a-z0-9]*(?:[.-][a-z0-9]+)+$"))throw new InvalidDataException("Invalid extension ID");
        if(manifest.ApiMajor!=ExtensionApi.Major||manifest.MinApiMinor>ExtensionApi.Minor)throw new InvalidDataException("Incompatible extension API");
        if(manifest.Trust!="trusted-dotnet")throw new InvalidDataException("Unsupported trust model");
        if(string.IsNullOrWhiteSpace(manifest.Name)||!Version.TryParse(manifest.Version,out _)||string.IsNullOrWhiteSpace(manifest.Assembly)||string.IsNullOrWhiteSpace(manifest.EntryType)||string.IsNullOrWhiteSpace(manifest.License)||manifest.Dependencies==null||manifest.Platforms==null||manifest.Dependencies.Distinct().Count()!=manifest.Dependencies.Length)throw new InvalidDataException("Invalid manifest metadata");
    }
    public void RecordFailure(string id,string reason){failures[id]=reason;Changed?.Invoke();}
    public IReadOnlyDictionary<string,string> Failures=>failures;
    HashSet<string> Desired(){
        var result=new HashSet<string>(StringComparer.Ordinal);bool added;
        do{added=false;foreach(var (id,e) in entries)if(!disabled.Contains(id)&&e.Phase!=ExtensionPhase.RestartRequired&&!result.Contains(id)&&e.Manifest.Dependencies.All(result.Contains)){result.Add(id);added=true;}}while(added);
        return result;
    }
    List<KeyValuePair<string,Entry>> Ordered(){
        var result=new List<KeyValuePair<string,Entry>>();var visited=new HashSet<string>(StringComparer.Ordinal);
        void Visit(string id){if(!visited.Add(id))return;var entry=entries[id];foreach(var dependency in entry.Manifest.Dependencies.Where(entries.ContainsKey).Order(StringComparer.Ordinal))Visit(dependency);result.Add(new(id,entry));}
        foreach(var id in entries.Keys.Order(StringComparer.Ordinal))Visit(id);return result;
    }
    void RecomputeLegacy(){
        var desired=Desired();
        foreach(var pair in Ordered().AsEnumerable().Reverse())if(active.Contains(pair.Key)&&!desired.Contains(pair.Key)){
            active.Remove(pair.Key);pair.Value.Phase=ExtensionPhase.Stopped;
            var disposal=pair.Value.Scope?.DisposeAsync()??ValueTask.CompletedTask;
            if(!disposal.IsCompletedSuccessfully){pair.Value.Phase=ExtensionPhase.RestartRequired;_ = disposal.AsTask().ContinueWith(t=>{_=t.Exception;},TaskScheduler.Default);}
        }
        foreach(var (id,e) in Ordered())if(desired.Contains(id)&&!active.Contains(id)&&e.Instance is not IFeatureLifecycle&&e.Manifest.Dependencies.All(active.Contains)){
            e.Phase=ExtensionPhase.Active;CreateScope(id,e);active.Add(id);
        }
    }
    public void SetEnabled(string id,bool enabled){
        if(managed||entries.Values.Any(e=>e.Instance is IFeatureLifecycle))throw new InvalidOperationException("Use SetEnabledAsync after starting lifecycle services");
        if(!entries.ContainsKey(id))throw new KeyNotFoundException(id);
        if(enabled)disabled.Remove(id);else disabled.Add(id);RecomputeLegacy();Changed?.Invoke();
    }
    public void SetInitialEnabled(string id,bool enabled){
        if(managed)throw new InvalidOperationException("Initial intent must be loaded before StartAsync");
        if(!entries.ContainsKey(id))throw new KeyNotFoundException(id);
        if(enabled)disabled.Remove(id);else disabled.Add(id);RecomputeLegacy();
    }
    public async Task StartAsync(CancellationToken cancellation=default){await transition.WaitAsync(cancellation);try{ObjectDisposedException.ThrowIf(disposed,this);managed=true;await ReconcileAsync(cancellation);}finally{transition.Release();Changed?.Invoke();}}
    public async Task SetEnabledAsync(string id,bool enabled,CancellationToken cancellation=default){
        await transition.WaitAsync(cancellation);
        try{ObjectDisposedException.ThrowIf(disposed,this);if(!entries.ContainsKey(id))throw new KeyNotFoundException(id);managed=true;
            if(enabled){disabled.Remove(id);if(entries[id].Phase==ExtensionPhase.Faulted)entries[id].Phase=ExtensionPhase.Stopped;}else disabled.Add(id);
            await ReconcileAsync(cancellation);
        }finally{transition.Release();Changed?.Invoke();}
    }
    async Task ReconcileAsync(CancellationToken cancellation){
        var desired=Desired();var ordered=Ordered();
        foreach(var (id,e) in ordered.AsEnumerable().Reverse())if(active.Contains(id)&&!desired.Contains(id))await StopEntryAsync(id,e);
        foreach(var (id,e) in ordered){
            if(!desired.Contains(id)||active.Contains(id)||e.Phase is ExtensionPhase.Faulted or ExtensionPhase.RestartRequired||!e.Manifest.Dependencies.All(active.Contains))continue;
            cancellation.ThrowIfCancellationRequested();e.Phase=ExtensionPhase.Starting;CreateScope(id,e);Task? start=null;
            try{
                if(e.Instance is IFeatureLifecycle feature){start=Task.Run(()=>feature.StartAsync(e.Scope!,e.Scope!.Stopping).AsTask());await start.WaitAsync(deadline,cancellation);}
                e.Phase=ExtensionPhase.Active;active.Add(id);failures.TryRemove(id,out _);
            }catch(Exception error)when(error is not OutOfMemoryException){
                if(start is {IsCompleted:false}){_ = start.ContinueWith(t=>{_=t.Exception;},TaskScheduler.Default);e.Phase=ExtensionPhase.RestartRequired;_ = e.Scope!.BeginStoppingAsync().ContinueWith(t=>{_=t.Exception;},TaskScheduler.Default);}
                else{await StopEntryAsync(id,e);if(e.Phase!=ExtensionPhase.RestartRequired)e.Phase=ExtensionPhase.Faulted;}
                Fail(id,error);
            }
        }
    }
    void Fail(string id,Exception error){failures[id]=error is PackageException package?package.Code+": "+package.Message:"Сбой расширения: "+error.GetType().Name;OperationalError?.Invoke(id,error);}
    async Task StopEntryAsync(string id,Entry entry){
        active.Remove(id);entry.Phase=ExtensionPhase.Stopping;
        using var timeout=new CancellationTokenSource(deadline);
        try{
            if(entry.Scope!=null)await entry.Scope.BeginStoppingAsync().WaitAsync(timeout.Token);
            if(entry.Instance is IFeatureLifecycle feature)await Task.Run(()=>feature.StopAsync(timeout.Token).AsTask()).WaitAsync(timeout.Token);
            if(entry.Scope!=null){await entry.Scope.DrainAsync(timeout.Token);await Task.Run(()=>entry.Scope.DisposeAsync().AsTask()).WaitAsync(timeout.Token);}
            entry.Phase=ExtensionPhase.Stopped;
        }catch(Exception error)when(error is not OutOfMemoryException){entry.Phase=ExtensionPhase.RestartRequired;Fail(id,error);}
    }
    public async Task StopAllAsync(){
        await transition.WaitAsync();try{foreach(var (id,e) in Ordered().AsEnumerable().Reverse())if(e.Phase is ExtensionPhase.Active or ExtensionPhase.Starting)await StopEntryAsync(id,e);}finally{transition.Release();Changed?.Invoke();}
    }
    public IReadOnlyList<ExtensionStatus> Statuses=>entries.Select(pair=>{
        var (id,e)=pair;string? reason=e.Phase==ExtensionPhase.RestartRequired?"Требуется перезапуск":e.Phase==ExtensionPhase.Faulted?"Ошибка запуска":disabled.Contains(id)?"Отключено пользователем":active.Contains(id)?null:e.Phase==ExtensionPhase.Starting?"Запускается":e.Phase==ExtensionPhase.Registered?"Ожидает запуска":"Ожидает зависимости: "+string.Join(", ",e.Manifest.Dependencies.Where(d=>!active.Contains(d)));
        return new ExtensionStatus(id,e.Manifest.Name,e.Manifest.Version,!disabled.Contains(id),active.Contains(id),reason);
    }).OrderBy(s=>s.Name,StringComparer.Ordinal).ToArray();
    IEnumerable<Entry> ActiveEntries=>entries.Where(p=>active.Contains(p.Key)).Select(p=>p.Value);
    public IReadOnlyList<Registered<SectionContribution>> Sections=>ActiveEntries.SelectMany(e=>e.Builder.Sections.Select(s=>new Registered<SectionContribution>(e.Manifest.Id,s))).OrderBy(s=>s.Contribution.Order).ThenBy(s=>s.Contribution.Id,StringComparer.Ordinal).ToArray();
    public IReadOnlyList<Registered<PageContribution>> Pages {
        get {
            var sections=Sections.Select(s=>s.Contribution.Id).ToHashSet(StringComparer.Ordinal);
            return ActiveEntries.SelectMany(e=>e.Builder.Pages.Where(p=>sections.Contains(p.SectionId)).Select(p=>new Registered<PageContribution>(e.Manifest.Id,p))).ToArray();
        }
    }
    public IReadOnlyList<Registered<NavigationContribution>> Navigation=>ActiveEntries.SelectMany(e=>e.Builder.Navigation.Where(n=>Pages.Any(p=>p.Contribution.Id==n.PageId&&p.Contribution.SectionId==n.SectionId)).Select(n=>new Registered<NavigationContribution>(e.Manifest.Id,n))).OrderBy(n=>n.Contribution.Order).ThenBy(n=>n.Contribution.Id,StringComparer.Ordinal).ToArray();
    public IReadOnlyList<Registered<ActionContribution>> Actions(string slot,IReadOnlyDictionary<string,string> args)=>ActiveEntries.SelectMany(e=>e.Builder.Actions.Where(a=>a.Slot==slot&&(a.IsAvailable?.Invoke(args)??true)).Select(a=>new Registered<ActionContribution>(e.Manifest.Id,a))).OrderBy(a=>a.Contribution.Order).ThenBy(a=>a.Contribution.Id,StringComparer.Ordinal).ToArray();
    public bool IsActive(string id)=>active.Contains(id);
    public Registered<SourceContribution>? Source(string id)=>ActiveEntries.SelectMany(e=>e.Builder.Sources.Select(s=>new Registered<SourceContribution>(e.Manifest.Id,s))).SingleOrDefault(s=>s.Contribution.Id==id);
    public IReadOnlyList<ExtensionManifest> Manifests=>entries.Values.Select(e=>e.Manifest).ToArray();
    public string? Home(string section)=>Navigation.FirstOrDefault(n=>n.Contribution.SectionId==section)?.Contribution.PageId??Pages.FirstOrDefault(p=>p.Contribution.SectionId==section)?.Contribution.Id;
    public void Dispose(){
        if(disposed)return;disposed=true;
        foreach(var (id,e) in Ordered().AsEnumerable().Reverse()){
            if(e.Phase==ExtensionPhase.RestartRequired)continue;
            if(e.Instance is IFeatureLifecycle&&e.Phase is ExtensionPhase.Active or ExtensionPhase.Starting){e.Phase=ExtensionPhase.RestartRequired;continue;}
            e.Phase=ExtensionPhase.Stopped;
            if(e.Scope!=null){var disposal=e.Scope.DisposeAsync();if(!disposal.IsCompletedSuccessfully){e.Phase=ExtensionPhase.RestartRequired;_ = disposal.AsTask().ContinueWith(t=>{_=t.Exception;},TaskScheduler.Default);continue;}}
            if(e.Instance is IDisposable d)try{d.Dispose();}catch(Exception error)when(error is not OutOfMemoryException){Fail(id,error);}
        }
        active.Clear();
        // Hung trusted code/resources remain quarantined until process exit, never reactivated.
        if(!RestartRequired){entries.Clear();lifetime.Dispose();}
    }
}
