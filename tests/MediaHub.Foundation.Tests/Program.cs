using MediaHub.Extensibility;
using MediaHub.Hosting;
using System.Security.Cryptography;
using System.Text.Json;

var results=new Dictionary<string,bool>();
void Check(string name,Action test){test();results[name]=true;}
void Assert(bool value){if(!value)throw new Exception("Assertion failed");}
void Reject(Action operation){try{operation();}catch(Exception){return;}throw new Exception("Expected rejection");}
ExtensionManifest Manifest(string id,params string[] deps)=>new(){Id=id,Name=id,Version="2026.4.9.6",Assembly="unused.dll",EntryType="Unused",Dependencies=deps};
IReadOnlyDictionary<string,string> ready=new Dictionary<string,string>{{"local","true"},{"id",Guid.NewGuid().ToString()}};

Check("registration_failure_is_atomic",()=>{
    using var r=new ExtensionRegistry();
    Reject(()=>r.Register(Manifest("test.failed"),new Fixture(b=>{b.AddSection(new("test.failed:section","Failed","books"));throw new Exception("fixture failure");})));
    Assert(r.Sections.Count==0&&r.Statuses.Count==0);
});
Check("duplicate_contribution_rejected_atomically",()=>{
    using var r=new ExtensionRegistry();Reject(()=>r.Register(Manifest("test.duplicate"),new Fixture(b=>{b.AddSection(new("test.duplicate:s","A","books"));b.AddSection(new("test.duplicate:s","B","books"));})));Assert(r.Sections.Count==0);
});
Check("foreign_id_cannot_hijack_registration",()=>{
    using var r=new ExtensionRegistry();Reject(()=>r.Register(Manifest("test.owner"),new Fixture(b=>b.AddSection(new("other.owner:s","A","books")))));Assert(r.Sections.Count==0);
});
Check("undeclared_cross_module_target_rejected",()=>{
    using var r=new ExtensionRegistry();Reject(()=>r.Register(Manifest("test.owner"),new Fixture(b=>b.AddPage(new("test.owner:p","other.section:s","A",c=>V.Text("A"))))));
});
Check("incompatible_major_rejected",()=>Reject(()=>ExtensionRegistry.ValidateManifest(Manifest("test.api") with{ApiMajor=99})));
Check("unsupported_minor_rejected",()=>Reject(()=>ExtensionRegistry.ValidateManifest(Manifest("test.api") with{MinApiMinor=99})));
Check("missing_dependency_inactive",()=>{
    using var r=new ExtensionRegistry();r.Register(Manifest("test.child","test.parent"),new Fixture(b=>b.AddSection(new("test.child:s","Child","books"))));Assert(!r.IsActive("test.child")&&r.Sections.Count==0&&r.Statuses[0].Reason!=null);
});
Check("cycles_do_not_activate_or_loop",()=>{
    using var r=new ExtensionRegistry();r.Register(Manifest("test.a","test.b"),new Fixture(_=>{}));r.Register(Manifest("test.b","test.a"),new Fixture(_=>{}));Assert(r.Statuses.All(s=>!s.Active));
});
Check("dependency_load_order_independent",()=>{
    using var r=new ExtensionRegistry();r.Register(Manifest("test.child","test.parent"),new Fixture(_=>{}));r.Register(Manifest("test.parent"),new Fixture(_=>{}));Assert(r.Statuses.All(s=>s.Active));
});
Check("duplicate_extension_rejected",()=>{
    using var r=new ExtensionRegistry();r.Register(Manifest("test.duplicate"),new Fixture(_=>{}));Reject(()=>r.Register(Manifest("test.duplicate"),new Fixture(_=>{})));Assert(r.Statuses.Count==1);
});
Check("unattached_pages_and_navigation_not_exposed",()=>{
    using var r=new ExtensionRegistry();r.Register(Manifest("test.orphan"),new Fixture(b=>{b.AddPage(new("test.orphan:p","test.orphan:s","P",c=>V.Text("P")));b.AddNavigation(new("test.orphan:n","test.orphan:s","test.orphan:p","N"));}));Assert(r.Pages.Count==0&&r.Navigation.Count==0);
});
var cleanupInRunner=args.Length>2;
var temp=cleanupInRunner?Path.GetFullPath(args[2]):Path.Combine(Path.GetTempPath(),"mediahub-foundation-tests-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temp);
try {
    Check("path_traversal_and_absolute_paths_rejected",()=>{Reject(()=>TrustedExtensionLoader.Contained(temp,"../outside"));Reject(()=>TrustedExtensionLoader.Contained(temp,Path.GetFullPath(temp)));});
    Check("preferences_persist_independent_intent",()=>{
        var path=Path.Combine(temp,"preferences.json");var p=new ExtensionPreferences(path);p.Enabled["media.video"]=false;p.Enabled["media.devices"]=true;p.Save();var read=new ExtensionPreferences(path);read.Load();Assert(!read.Enabled["media.video"]&&read.Enabled["media.devices"]);
    });
    Check("corrupt_preferences_preserved",()=>{
        var path=Path.Combine(temp,"corrupt.json");File.WriteAllText(path,"invalid-json");var p=new ExtensionPreferences(path);p.Load();Assert(p.Error!=null);Reject(p.Save);Assert(File.ReadAllText(path)=="invalid-json");
    });
    Check("invalid_catalog_does_not_crash_host",()=>{
        var folder=Path.Combine(temp,"bad-catalog");Directory.CreateDirectory(folder);File.WriteAllText(Path.Combine(folder,"catalog.json"),"invalid-json");using var r=new ExtensionRegistry();using var loader=new TrustedExtensionLoader();loader.LoadCatalog(folder,r,"windows");Assert(r.Statuses.Count==0&&r.Failures.ContainsKey("catalog"));
    });
    Check("null_catalog_entry_is_isolated",()=>{
        var folder=Path.Combine(temp,"null-catalog");Directory.CreateDirectory(folder);File.WriteAllText(Path.Combine(folder,"catalog.json"),"[null]");using var r=new ExtensionRegistry();using var loader=new TrustedExtensionLoader();loader.LoadCatalog(folder,r,"windows");Assert(r.Failures.Count==1);
    });
    Check("tampered_manifest_rejected_before_execution",()=>{
        var folder=Path.Combine(temp,"tamper");Directory.CreateDirectory(Path.Combine(folder,"package"));File.WriteAllText(Path.Combine(folder,"package/manifest.json"),"{}");File.WriteAllText(Path.Combine(folder,"catalog.json"),JsonSerializer.Serialize(new[]{new CatalogEntry("package",new string('0',64),new string('0',64))}));using var r=new ExtensionRegistry();using var loader=new TrustedExtensionLoader();loader.LoadCatalog(folder,r,"windows");Assert(r.Statuses.Count==0&&r.Failures.Count==1);
    });
    Check("unsupported_platform_rejected_before_execution",()=>{
        var folder=Path.Combine(temp,"platform");Directory.CreateDirectory(Path.Combine(folder,"package"));var file=Path.Combine(folder,"package/manifest.json");File.WriteAllText(file,JsonSerializer.Serialize(Manifest("test.platform") with{Platforms=["android"]}));var hash=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));File.WriteAllText(Path.Combine(folder,"catalog.json"),JsonSerializer.Serialize(new[]{new CatalogEntry("package",hash,new string('0',64))}));using var r=new ExtensionRegistry();using var loader=new TrustedExtensionLoader();loader.LoadCatalog(folder,r,"windows");Assert(r.Statuses.Count==0&&r.Failures.Count==1);
    });
    Check("tampered_assembly_rejected_before_execution",()=>{
        var folder=Path.Combine(temp,"assembly-tamper");Directory.CreateDirectory(Path.Combine(folder,"package"));var file=Path.Combine(folder,"package/manifest.json");File.WriteAllText(file,JsonSerializer.Serialize(Manifest("test.tamper")));File.WriteAllText(Path.Combine(folder,"package/unused.dll"),"not-a-real-assembly");var hash=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));File.WriteAllText(Path.Combine(folder,"catalog.json"),JsonSerializer.Serialize(new[]{new CatalogEntry("package",hash,new string('0',64))}));using var r=new ExtensionRegistry();using var loader=new TrustedExtensionLoader();loader.LoadCatalog(folder,r,"windows");Assert(r.Statuses.Count==0&&r.Failures.Values.Single().Contains("SHA256"));
    });
    using var registry=new ExtensionRegistry();using var realLoader=new TrustedExtensionLoader();
    realLoader.LoadCatalog(args[0],registry,"windows");
    Check("three_real_dlls_load_shared_contract_identity",()=>Assert(registry.Statuses.Count==3&&registry.Statuses.All(s=>s.Active)&&registry.Failures.Count==0));
    Check("video_loads_alone_without_retired_packages",()=>{
        var source=Path.GetFullPath(args[0]);var folder=Path.Combine(temp,"video-only");Directory.CreateDirectory(Path.Combine(folder,"media.video"));
        var entries=JsonSerializer.Deserialize<CatalogEntry[]>(File.ReadAllText(Path.Combine(source,"catalog.json")),new JsonSerializerOptions{PropertyNameCaseInsensitive=true})!;
        var entry=entries.Single(e=>e.Directory=="media.video");
        foreach(var file in Directory.GetFiles(Path.Combine(source,"media.video")))File.Copy(file,Path.Combine(folder,"media.video",Path.GetFileName(file)));
        File.WriteAllText(Path.Combine(folder,"catalog.json"),JsonSerializer.Serialize(new[]{entry}));
        using var onlyVideo=new ExtensionRegistry();using var loader=new TrustedExtensionLoader();loader.LoadCatalog(folder,onlyVideo,"windows");
        Assert(onlyVideo.Statuses.Count==1&&onlyVideo.IsActive("media.video")&&onlyVideo.Failures.Count==0&&onlyVideo.Pages.Count==9&&onlyVideo.Navigation.Count==4&&onlyVideo.Actions("video.playback",ready).Count==1);
        Assert(!Directory.GetDirectories(source).Any(p=>Path.GetFileName(p).StartsWith("media.video.",StringComparison.Ordinal)));
    });
    Check("documents_and_reader_are_one_package_and_toggle",()=>{
        Assert(!registry.Statuses.Any(e=>e.Id=="media.documents.reader"));
        Assert(registry.Pages.Count(p=>p.OwnerId=="media.documents")==2&&registry.Actions("documents.read",ready).Single().OwnerId=="media.documents");
        registry.SetEnabled("media.documents",false);Assert(!registry.Pages.Any(p=>p.OwnerId=="media.documents")&&registry.Actions("documents.read",ready).Count==0&&registry.IsActive("media.video"));
        registry.SetEnabled("media.documents",true);Assert(registry.Pages.Any(p=>p.Contribution.Id=="media.documents:reader.page"));
    });
    Check("sidebar_has_only_section_modules",()=>Assert(registry.Sections.Select(s=>s.Contribution.Title).SequenceEqual(["Видео","Документы","Устройства"])));
    Check("sites_navigation_belongs_to_video",()=>Assert(registry.Navigation.Any(n=>n.Contribution.Title=="Сайты"&&n.Contribution.SectionId=="media.video:section")&&!registry.Sections.Any(s=>s.Contribution.Title is "Фильмы" or "Сериалы" or "Сайты")));
    Check("all_video_features_have_one_owner_and_namespace",()=>{
        var pages=registry.Pages.Where(p=>p.Contribution.SectionId=="media.video:section").ToArray();
        Assert(pages.Length==9&&pages.All(p=>p.OwnerId=="media.video"&&p.Contribution.Id.StartsWith("media.video:",StringComparison.Ordinal)));
        Assert(registry.Statuses.Count(s=>s.Id.StartsWith("media.video",StringComparison.Ordinal))==1);
        foreach(var slot in new[]{"video.playback","video.organization","video.download.plan","media.video:section:add"})Assert(registry.Actions(slot,ready).Single().OwnerId=="media.video");
    });
    Check("disable_parent_cascades_pages_actions_navigation",()=>{registry.SetEnabled("media.video",false);Assert(registry.Sections.Count==2&&registry.Pages.All(p=>p.Contribution.SectionId!="media.video:section")&&registry.Navigation.All(n=>n.Contribution.SectionId!="media.video:section")&&registry.Actions("video.playback",ready).Count==0);});
    Check("reenable_restores_dependency_graph",()=>{registry.SetEnabled("media.video",true);Assert(registry.Statuses.All(s=>s.Active)&&registry.Actions("video.playback",ready).Count==1);});
    Check("device_intent_is_independent_of_unified_video",()=>{registry.SetEnabled("media.devices",false);registry.SetEnabled("media.video",false);registry.SetEnabled("media.video",true);Assert(!registry.IsActive("media.devices")&&registry.IsActive("media.video")&&registry.Pages.Count(p=>p.OwnerId=="media.video")==9);registry.SetEnabled("media.devices",true);});
    Check("playback_not_offered_for_remote_incomplete_fixture",()=>Assert(registry.Actions("video.playback",new Dictionary<string,string>{{"local","false"}}).Count==0));
    Check("all_module_pages_build_without_avalonia_dependency",()=>{
        foreach(var page in registry.Pages){var node=page.Contribution.Build(new FakeContext());Assert(node!=null);}
    });
    if(args.Length>1)Check("generated_extension_adds_sidebar_section_without_host_change",()=>{
        var generated=Path.GetFullPath(args[1]);var folder=Path.Combine(temp,"generated");Directory.CreateDirectory(Path.Combine(folder,"sample.notes"));
        var manifest=JsonSerializer.Deserialize<ExtensionManifest>(File.ReadAllText(Path.Combine(generated,"manifest.json")),new JsonSerializerOptions{PropertyNameCaseInsensitive=true})!;
        var manifestPath=Path.Combine(folder,"sample.notes/manifest.json");var assemblyPath=Path.Combine(folder,"sample.notes",manifest.Assembly);
        File.Copy(Path.Combine(generated,"manifest.json"),manifestPath);File.Copy(Path.Combine(generated,"bin/Release/net10.0",manifest.Assembly),assemblyPath);
        File.WriteAllText(Path.Combine(folder,"catalog.json"),JsonSerializer.Serialize(new[]{new CatalogEntry("sample.notes",Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(manifestPath))),Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(assemblyPath))))}));
        realLoader.LoadCatalog(folder,registry,"windows");Assert(registry.Sections.Count==4&&registry.Sections.Any(s=>s.Contribution.Id=="sample.notes:section")&&registry.Failures.Count==0);
    });
}finally {
    var target=Path.GetFullPath(temp);
    var tempRoot=Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
    if(!target.StartsWith(tempRoot,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal)||!Path.GetFileName(target).StartsWith("mediahub-foundation-tests-",StringComparison.Ordinal))throw new InvalidOperationException("Unsafe test cleanup target");
    if(!cleanupInRunner)Directory.Delete(target,true); // The runner removes loaded fixture DLLs after process exit on Windows.
}
Console.WriteLine(JsonSerializer.Serialize(new{passed=true,checks=results,count=results.Count},new JsonSerializerOptions{WriteIndented=true}));

sealed class Fixture(Action<IExtensionRegistrar> register) : IExtension { public void Register(IExtensionRegistrar r)=>register(r); }
sealed class FakeContext : IExtensionContext {
    public bool Compact=>false;public string Search=>"";public IReadOnlyDictionary<string,string> Arguments=>new Dictionary<string,string>();
    public void Navigate(string pageId,IReadOnlyDictionary<string,string>? args=null){}public void Refresh(){}public void ShowDialog(string title,ViewNode content){}public void CloseDialog(){}public void Notify(string message){}
}
