using System.Collections.Concurrent;
using System.Text.Json;
using Avalonia.Threading;
using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
using MediaHub.Hosting;

namespace MediaHub.Desktop;

public sealed partial class ShellWindow {
    ExtensionPackageStore? packages;
    IReadOnlyDictionary<string,PackageActivation> packageBoot=new Dictionary<string,PackageActivation>();
    string packageError="";
    (string Page,IReadOnlyDictionary<string,string> Args)? deferredPackageRoute;
    bool startupNavigation;
    readonly ConcurrentDictionary<(string Owner,long Generation,string Source),Lazy<ScopedSource>> sourceLeases=new();
    IReadOnlyList<Grant> ExtensionGrants(string owner)=>owner switch{
        "media.devices"=>[new(Right.PeerDiscover,"lan"),new(Right.PeerPair,"lan"),new(Right.PeerControl,"lan"),new(Right.Playback,"peer")],
        "media.video"=>[new(Right.DownloadCreate,"local"),new(Right.DownloadControl,"local"),new(Right.OpenExternalLink,"web"),new(Right.Playback,"media"),new(Right.FileRead,"import"),new(Right.FilePlan,"media"),new(Right.FileCommit,"media"),new(Right.LibraryRead,"media"),new(Right.LibraryWrite,"media")],
        "media.documents"=>[new(Right.DocumentRead,"documents"),new(Right.DocumentWrite,"documents"),new(Right.FileRead,"documents"),new(Right.OpenExternalLink,"web")],
        _=>packageBoot.TryGetValue(owner,out var p)?p.Manifest.Permissions.Host.Where(g=>p.Installed.Selected.Consent.Host.Contains(g.Key,StringComparer.Ordinal)).Select(g=>g.ToGrant()).ToArray():[]
    };
    async Task<HashSet<string>> InitializePackagesAsync(){
        var failed=new HashSet<string>(StringComparer.Ordinal);if(profileStore==null)return failed;
        try{
            packages=new(options.ProfileRoot,OperatingSystem.IsWindows()?"windows":"linux",["media.video","media.documents","media.devices"],new(profileStore.ExportExtensionStateAsync,profileStore.RestoreExtensionStateAsync));
            var selected=await Task.Run(()=>packages.PrepareBootAsync());packageBoot=selected.ToDictionary(p=>p.Installed.Id,StringComparer.Ordinal);
            var available=Registry.Manifests.ToDictionary(m=>m.Id,m=>m.Version,StringComparer.Ordinal);foreach(var p in selected)available[p.Manifest.Id]=p.Manifest.Version;
            foreach(var p in selected){
                string? dependency=ExtensionPackageStore.DependencyError(p.Manifest,available);if(dependency!=null){Registry.RecordFailure(p.Manifest.Id,dependency);continue;}
                try{loader.LoadPackage(p,Registry,OperatingSystem.IsWindows()?"windows":"linux");}
                catch(Exception e)when(e is not OutOfMemoryException){failed.Add(p.Manifest.Id);Registry.RecordFailure(p.Manifest.Id,"Не удалось загрузить пакет: "+e.GetBaseException().GetType().Name);_ =ReportErrorAsync("package.load-failed",e);}
            }
            if(packages.RecoveryNotice!=null)notice=packages.RecoveryNotice;
        }catch(Exception e)when(e is not OutOfMemoryException){packageError=e is PackageException pe?pe.Message:"Не удалось открыть каталог расширений. Его файлы сохранены; встроенные разделы доступны.";_ =ReportErrorAsync("package.store-failed",e);}
        return failed;
    }
    async Task CompletePackagesBootAsync(HashSet<string> failed){
        if(packages==null)return;foreach(var entry in Registry.Lifecycle.Where(e=>packageBoot.ContainsKey(e.Id)&&e.Phase is ExtensionPhase.Faulted or ExtensionPhase.RestartRequired))failed.Add(entry.Id);
        await packages.CompleteBootAsync(failed);
        // A saved external route is restored only if it exists after successful activation.
        if(!startupNavigation&&deferredPackageRoute is {} route&&Registry.Pages.Any(p=>p.Contribution.Id==route.Page)){pageId=route.Page;arguments=route.Args;}
        deferredPackageRoute=null;
    }
    ISourceProvider PackageSource(string owner,IManagedCapabilityScope scope,string id){
        if(!scope.Allows(new(Right.SourceHttp,id)))throw new UnauthorizedAccessException("SourceHttp permission required");
        SourceContribution Lookup(){
            var source=Registry.Source(id)??throw new InvalidOperationException("Источник не установлен или отключён.");
            if(source.OwnerId!=owner&&!Registry.Manifests.Single(m=>m.Id==owner).Dependencies.Contains(source.OwnerId))throw new InvalidOperationException("Declare the source package dependency first");return source.Contribution;
        }
        var contribution=Dispatcher.UIThread.CheckAccess()?Lookup():Dispatcher.UIThread.InvokeAsync(Lookup).GetAwaiter().GetResult();
        foreach(var key in sourceLeases.Keys)if(key.Owner==owner&&key.Generation!=scope.Generation)sourceLeases.TryRemove(key,out _);
        var cacheKey=(owner,scope.Generation,id);var lease=sourceLeases.GetOrAdd(cacheKey,_=>new(()=>scope.Own(new ScopedSource(scope,id,contribution.Create(scope))),LazyThreadSafetyMode.ExecutionAndPublication));
        try{return lease.Value;}catch{sourceLeases.TryRemove(cacheKey,out _);throw;}
    }
    async ValueTask<Result<byte[]>> PackageAssetAsync(string owner,IManagedCapabilityScope scope,string key,CancellationToken ct){
        if(!scope.IsCurrent||!packageBoot.TryGetValue(owner,out var package))return Result<byte[]>.Fail("asset-unavailable","Ресурс расширения недоступен.");
        Result<byte[]>? result=null;await scope.RunAsync(async stop=>{
            using var linked=CancellationTokenSource.CreateLinkedTokenSource(stop,ct);try{var bytes=await PackageAssets.ImageAsync(package,key,linked.Token);result=scope.IsCurrent?Result<byte[]>.Ok(bytes):Result<byte[]>.Fail("module-unavailable","Расширение отключено.");}
            catch(PackageException e){result=Result<byte[]>.Fail(e.Code,e.Message);}catch(OperationCanceledException){result=Result<byte[]>.Fail("cancelled","Чтение отменено.");}
            catch(Exception e)when(e is not OutOfMemoryException){result=Result<byte[]>.Fail("asset-failed","Ресурс не удалось прочитать.");}
        });return result!;
    }
    static bool SameActivation(InstalledPackage entry,PackageActivation active)=>entry.Selected.Digest==active.Installed.Selected.Digest&&entry.Selected.Consent.TrustedDotnet==active.Installed.Selected.Consent.TrustedDotnet&&entry.Selected.Consent.Host.Order().SequenceEqual(active.Installed.Selected.Consent.Host.Order())&&entry.Selected.Consent.NetworkDomains.Order().SequenceEqual(active.Installed.Selected.Consent.NetworkDomains.Order());
    async Task StopPackageAsync(string id,CancellationToken ct){if(Registry.Statuses.Any(s=>s.Id==id))await Registry.SetEnabledAsync(id,false,ct);}
    async Task PackageChangeAsync(string id,Func<Task> change){
        if(extensionBusy||shuttingDown)return;extensionBusy=true;
        bool wasActive=Registry.IsActive(id);
        try{await change();WriteRuntimeReport();}
        catch{
            if(wasActive&&packages?.Installed.SingleOrDefault(p=>p.Id==id) is {} old&&packageBoot.TryGetValue(id,out var loaded)&&SameActivation(old,loaded)&&!Registry.RestartRequired)await Registry.SetEnabledAsync(id,true);
            throw;
        }finally{extensionBusy=false;BuildShell();}
    }
}
