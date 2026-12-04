using System.Diagnostics;
using System.Text.Json;
using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
using MediaHub.Hosting;
using MediaHub.Infrastructure;

// Selective stage10 acceptance. Every invocation is recorded by the external
// stage ledger; it never falls through to the historical all-project suite.
internal static class ExtensionScenarios {
    static readonly List<object> observations=[];
    static void Check(bool value,string what){if(!value)throw new InvalidDataException(what);observations.Add(new{check=what,passed=true});}
    public static async Task Run(string[] args){
        string scenario=args[0],root=Path.GetFullPath(args[1]),report=Path.GetFullPath(args[2]);Directory.CreateDirectory(root);
        try{
            switch(scenario){
                case "note":await Note(root,args[3],args[4],args[5]);break;
                case "update":await Update(root,args[3],args[4],args[5]);break;
                case "crash-boot":await CrashBoot(root,args[3]);break;
                case "failed-update":await FailedUpdate(root,args[3],args[4]);break;
                case "broker":await Broker(args[3]);break;
                case "reject":await Reject(root,args[3],args[4]);break;
                case "worker":await Worker(args[3]);break;
                case "source":await Source(root,args[3],args[4]);break;
                default:throw new ArgumentException("Unknown extension scenario");
            }
            await File.WriteAllTextAsync(report,JsonSerializer.Serialize(new{passed=true,scenario,observations},new JsonSerializerOptions{WriteIndented=true}));
        }catch(Exception e){await File.WriteAllTextAsync(report,JsonSerializer.Serialize(new{passed=false,scenario,error=e.ToString(),observations},new JsonSerializerOptions{WriteIndented=true}));throw;}
    }
    static ExtensionPackageStore Store(SqliteProfile p)=>new(p.DirectoryPath,OperatingSystem.IsWindows()?"windows":"linux",["media.video","media.documents","media.devices"],new(p.ExportExtensionStateAsync,p.RestoreExtensionStateAsync));
    static Task Stop(string id,CancellationToken ct)=>Task.CompletedTask;
    static async Task Install(ExtensionPackageStore store,string file){var preview=await store.PreviewAsync(file);await store.InstallAsync(preview.Ticket,new(preview.Digest,preview.Manifest.Kind=="trusted-feature",preview.Manifest.Permissions.Host.Select(p=>p.Key).ToArray(),preview.Manifest.Permissions.NetworkDomains),Stop);}
    sealed class Context(ExtensionRegistry registry,string id):ISourceExtensionContext {
        public bool Compact=>false;public string Search=>"";public IReadOnlyDictionary<string,string> Arguments=>new Dictionary<string,string>();public IManagedCapabilityScope Scope=>registry.Scope(id);
        public void Navigate(string pageId,IReadOnlyDictionary<string,string>? arguments=null){}public void Refresh(){}public void ShowDialog(string title,ViewNode content){}public void CloseDialog(){}public void Notify(string message){lock(observations)observations.Add(new{notification=message});}public ISourceProvider GetSource(string sourceId)=>throw new NotSupportedException();public void Post(Action update){if(registry.IsActive(id))update();}
    }
    static IEnumerable<ViewNode> Nodes(ViewNode view){yield return view;foreach(var c in view.Children)foreach(var n in Nodes(c))yield return n;}
    static ViewNode Page(ExtensionRegistry r,string id,Context c)=>r.Pages.Single(p=>p.OwnerId==id).Contribution.Build(c);
    static async Task Wait(Func<Task<bool>> condition){var watch=Stopwatch.StartNew();while(watch.Elapsed<TimeSpan.FromSeconds(15)){if(await condition())return;await Task.Delay(25);}throw new TimeoutException("Expected persisted state not reached");}
    static async Task<ExtensionRegistry> Boot(ExtensionPackageStore store,SqliteProfile profile,TrustedExtensionLoader loader){
        var activation=await store.PrepareBootAsync();var r=new ExtensionRegistry(profile.ForExtension,grantFactory:id=>activation.Single(a=>a.Installed.Id==id).Installed.Selected.Consent.Host.Select(k=>activation.Single(a=>a.Installed.Id==id).Manifest.Permissions.Host.Single(p=>p.Key==k).ToGrant()).ToArray());
        r.OperationalError+=(id,e)=>observations.Add(new{owner=id,error=e.ToString()});
        foreach(var p in activation)loader.LoadPackage(p,r,OperatingSystem.IsWindows()?"windows":"linux");await r.StartAsync();
        await store.CompleteBootAsync(r.Lifecycle.Where(l=>l.Phase is ExtensionPhase.Faulted or ExtensionPhase.RestartRequired).Select(l=>l.Id).ToHashSet());
        Check(r.Statuses.All(s=>s.Active),"Installed packages activated: "+string.Join(';',r.Failures.Select(p=>p.Key+"="+p.Value)));return r;
    }
    static async Task Note(string root,string package,string id,string kind){
        await using var p=new SqliteProfile(root);using var store=Store(p);await Install(store,package);await p.WriteAsync("org.other.module","note","\"untouched\"");
        const string text="Проверка внешнего расширения — ёж, 42 🔖";string key=kind=="portable"?"portable-state":"note";
        using(var loader=new TrustedExtensionLoader())using(var r=await Boot(store,p,loader)){
            var c=new Context(r,id);var initial=Page(r,id,c);var oldInput=Nodes(initial).Single(n=>n.Kind==ViewKind.Input);oldInput.Change!(text);
            Nodes(initial).Single(n=>n.Kind==ViewKind.Button&&n.Text=="Сохранить").Click!();
            await Wait(async()=>{string? raw=await p.ReadAsync(id,key);return raw!=null&&(kind=="portable"?JsonDocument.Parse(raw).RootElement.GetProperty("saved").GetString()==text:JsonSerializer.Deserialize<string>(raw)==text);});
            await Wait(()=>Task.FromResult(Nodes(Page(r,id,c)).Any(n=>n.Kind==ViewKind.Text&&n.Text=="Заметка сохранена.")));
            var current=Page(r,id,c);Nodes(current).Single(n=>n.Kind==ViewKind.Input).Change!("не сохранять");
            if(kind=="portable")await Wait(()=>Task.FromResult(Nodes(Page(r,id,c)).Single(n=>n.Kind==ViewKind.Input).Value=="не сохранять"));
            Nodes(Page(r,id,c)).Single(n=>n.Kind==ViewKind.Button&&n.Text=="Отменить изменения").Click!();
            await Wait(()=>Task.FromResult(Nodes(Page(r,id,c)).Single(n=>n.Kind==ViewKind.Input).Value==text));
            var scope=r.Scope(id);var stale=Page(r,id,c);await r.SetEnabledAsync(id,false);await store.SetEnabledAsync(id,false,Stop);
            bool denied=false;try{await scope.State.WriteAsync("note","\"stale\"");}catch(InvalidOperationException){denied=true;}Check(denied,"Stopped generation cannot write private state");
            // Stale reducer delegates cannot act after disable. Trusted C# can keep
            // ordinary in-memory delegates; host service scope still denies writes.
            if(kind=="portable")Nodes(stale).Single(n=>n.Kind==ViewKind.Button&&n.Text=="Сохранить").Click!();
            await r.StopAllAsync();
        }
        await store.SetEnabledAsync(id,true,Stop);
        using(var loader=new TrustedExtensionLoader())using(var r=await Boot(store,p,loader)){var c=new Context(r,id);Check(Nodes(Page(r,id,c)).Single(n=>n.Kind==ViewKind.Input).Value==text,"Saved UTF-8 note restored after disable/re-enable and code reload");await r.StopAllAsync();}
        Check(await p.ReadAsync("org.other.module","note")=="\"untouched\"","Other extension state unchanged");
    }
    static async Task Update(string root,string first,string second,string id){
        await using var p=new SqliteProfile(root);using var store=Store(p);await Install(store,first);await p.WriteAsync(id,"note","\"before update\"");await p.WriteAsync("org.other.module","note","\"other\"");
        await Install(store,second);Check(await p.ReadAsync(id,"note")=="\"before update\"","Upgrade preserves private state");
        using(var loader=new TrustedExtensionLoader())using(var r=await Boot(store,p,loader)){Check(store.Installed.Single().Selected.Version=="2026.4.10.2","New exact package version active");await r.Scope(id).State.WriteAsync("note","\"new version state\"");await r.StopAllAsync();}
        await store.RollbackAsync(id,Stop);
        using(var loader=new TrustedExtensionLoader())using(var r=await Boot(store,p,loader)){Check(store.Installed.Single().Selected.Version=="2026.4.10.1","Previous version selected");Check(await p.ReadAsync(id,"note")=="\"before update\"","Rollback restores previous version private checkpoint");Check(await p.ReadAsync("org.other.module","note")=="\"other\"","Rollback does not overwrite unrelated module");await r.StopAllAsync();}
        await store.RemoveAsync(id,Stop);Check(store.Installed.Length==0&&await p.ReadAsync(id,"note")=="\"before update\"","Removal stops activation and retains user state");
    }
    static async Task CrashBoot(string root,string package){
        await using var p=new SqliteProfile(root);string id;
        using(var store=Store(p)){await Install(store,package);id=store.Installed.Single().Id;Check((await store.PrepareBootAsync()).Length==1,"Boot journal written before extension code");}
        using(var store=Store(p)){var active=await store.PrepareBootAsync();Check(active.Length==0&&!store.Installed.Single().Enabled&&store.RecoveryNotice!=null,"Incomplete initial boot quarantines package and preserves code");await store.CompleteBootAsync(new HashSet<string>());}
        Check(Directory.Exists(Path.Combine(root,"packages","versions",id)),"Recovery keeps original package for diagnosis");
    }
    static async Task FailedUpdate(string root,string first,string second){
        await using var p=new SqliteProfile(root);string id;
        using(var store=Store(p)){
            await Install(store,first);id=store.Installed.Single().Id;await store.PrepareBootAsync();await store.CompleteBootAsync(new HashSet<string>());
            await p.WriteAsync(id,"note","\"last good\"");await Install(store,second);await p.WriteAsync(id,"note","\"partial new state\"");
            await store.PrepareBootAsync(); // Simulate process death before completing startup.
        }
        using(var store=Store(p))using(var loader=new TrustedExtensionLoader())using(var registry=await Boot(store,p,loader)){
            Check(store.Installed.Single().Selected.Version=="2026.4.10.1"&&store.RecoveryNotice!=null,"Incomplete upgrade returns to previous exact version");
            Check(await p.ReadAsync(id,"note")=="\"last good\"","Failed upgrade restores last good private state");await registry.StopAllAsync();
        }
    }
    static async Task Broker(string mode){
        string url=mode switch{"private"=>"https://localtest.me/","userinfo"=>"https://archive.org@invalid.example/","domain"=>"https://example.com/","port"=>"https://archive.org:444/",_=>throw new ArgumentException()};
        bool active=true;await using var broker=new SourceHttpBroker(["archive.org","localtest.me"],default,()=>active);string? denied=null;
        try{await broker.GetAsync(url,default);}catch(Exception e){for(Exception? at=e;at!=null;at=at.InnerException)if(at is PackageException p)denied=p.Code;}
        Check(denied==(mode=="private"?"source-private-network":"source-domain"),"Forbidden source connection denied before socket/TLS: "+denied);
        // A denied request must release its slot; a subsequent explicitly allowed
        // request still works, then disabling prevents another connection.
        var good=await broker.GetAsync("https://archive.org/metadata/big_buck_bunny_720p_1mb",default);Check(good.Status==200&&good.Body.Contains("metadata"),"Broker remains usable after denied request");
        active=false;bool stopped=false;try{await broker.GetAsync("https://archive.org/metadata/big_buck_bunny_720p_1mb",default);}catch(PackageException e){stopped=e.Code=="source-disabled";}Check(stopped,"Disabled broker cannot make another request");
    }
    static async Task Reject(string root,string package,string mode){
        await using var p=new SqliteProfile(root);using var store=Store(p);bool rejected=false;string code="";
        try{var preview=await store.PreviewAsync(package);if(mode=="consent")await store.InstallAsync(preview.Ticket,PackageConsent.None(preview.Digest),Stop);else if(mode=="changed"){await File.AppendAllTextAsync(package,"changed");await store.InstallAsync(preview.Ticket,new(preview.Digest,true,[],[]),Stop);}else throw new InvalidDataException("Invalid archive was accepted");}
        catch(PackageException e){rejected=true;code=e.Code;}
        Check(rejected&&store.Installed.Length==0,"Invalid package/consent rejected without activation: "+code);Check((await store.PrepareBootAsync()).Length==0,"Rejected package contributes no code at boot");await store.CompleteBootAsync(new HashSet<string>());
    }
    static async Task Worker(string mode){
        string script=mode switch{"loop"=>"function reduce(x){while(true){};}","clr"=>"function reduce(x){return {clr:typeof System,node:typeof require,fetch:typeof fetch};}","regex"=>"function reduce(x){return /^(a+)+$/.test('a'.repeat(10000)+'!');}",_=>throw new ArgumentException()};
        var timer=Stopwatch.StartNew();bool stopped=false;
        try{var value=await new JsonScript(script,true).InvokeAsync("reduce",new{},default);if(mode=="clr")Check(value.EnumerateObject().All(p=>p.Value.GetString()=="undefined"),"CLR/Node/network globals absent");else throw new InvalidDataException("Unbounded script accepted");}catch(PackageException e){if(mode=="clr")throw;stopped=true;observations.Add(new{stopped=e.Code});}
        Check(mode=="clr"||stopped&&timer.Elapsed<TimeSpan.FromSeconds(8),"Worker bounded and parent survived");
        var healthy=await new JsonScript("function reduce(x){return {value:42};}",true).InvokeAsync("reduce",new{},default);Check(healthy.GetProperty("value").GetInt32()==42,"Healthy invocation succeeds after worker failure");
    }
    sealed class VideoDependency:IExtension{public void Register(IExtensionRegistrar r)=>r.AddSection(new("media.video:section","Видео","video"));}
    static async Task Source(string root,string package,string mode){
        await using var p=new SqliteProfile(root);using var store=Store(p);await Install(store,package);var active=await store.PrepareBootAsync();var a=active.Single();string id=a.Manifest.Id;
        using var r=new ExtensionRegistry(p.ForExtension,grantFactory:_=>mode=="denied"?[]:a.Manifest.Permissions.Host.Select(v=>v.ToGrant()).ToArray());using var loader=new TrustedExtensionLoader();
        r.Register(new(){Id="media.video",Name="Видео",Version="2026.4.10.46",Assembly="unused.dll",EntryType="unused"},new VideoDependency());loader.LoadPackage(a,r,OperatingSystem.IsWindows()?"windows":"linux");await r.StartAsync();await store.CompleteBootAsync(r.Failures.Keys.ToHashSet());Check(r.IsActive(id),"Source adapter active without site-specific host code");
        var provider=r.Source(id)!.Contribution.Create(r.Scope(id));
        try{
            var result=await provider.SearchAsync(new("Big Buck Bunny",null,5),default);
            if(mode=="denied"){Check(!result.Success&&result.Error!.Code=="source-disabled","Missing SourceHttp grant denies network search");}
            else{Check(result.Success,"Real HTTPS search succeeds: "+result.Error?.Code);Check(result.Value!.Items.Count>0,"Search returns real results");var release=result.Value.Items[0].Release;var details=await ((ISourceDetails)provider).GetReleaseAsync(release,default);Check(details.Success&&details.Value!.Title.Length>0,"Release metadata resolved");var links=await ((ISourceLinks)provider).LinksAsync(details.Value!.Release,default);Check(links.Success&&links.Value!.Count>0,"Source returns inert download links for explicit user action");observations.Add(new{release,details.Value.Title,links=links.Value!.Select(l=>new{l.Label,l.Address})});}
        }finally{if(provider is IAsyncDisposable d)await d.DisposeAsync();await r.StopAllAsync();}
    }
}
