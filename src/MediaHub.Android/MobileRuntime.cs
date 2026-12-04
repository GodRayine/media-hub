using MediaHub.Infrastructure;
using MediaHub.Hosting;
using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
using System.Text.Json;
using MediaHub.Infrastructure.Downloads;
namespace MediaHub.Android;

// Services belong to the process, views to activities. Rotation never opens a
// second writer/profile or starts a duplicate extension worker.
sealed class MobileRuntime {
    static readonly Lazy<Task<MobileRuntime>> current=new(()=>Task.Run(Open));
    internal static Task<MobileRuntime> Current=>current.Value;
    internal static void PeerVisibility(bool active){if(current.IsValueCreated)_ =ApplyVisibility(active);}
    static async Task ApplyVisibility(bool active){try{(await current.Value).Peers.SetAutomatic(active);}catch(Exception){} }
    internal readonly SqliteProfile Profile;
    internal readonly DocumentLibrary Documents;
    internal readonly ExtensionRegistry Registry;
    internal readonly DownloadManager Downloads;
    internal readonly MediaDirectory Media;
    internal readonly LocalMediaImport Imports;
    internal readonly VideoLibrary Library;
    internal readonly MobileImportWorkspace MobileImports;
    internal readonly PeerWorkspace Peers;
    MobileRuntime(SqliteProfile profile,DocumentLibrary documents,ExtensionRegistry registry,DownloadManager downloads,MediaDirectory media,LocalMediaImport imports,VideoLibrary library,MobileImportWorkspace mobileImports,PeerWorkspace peers){Profile=profile;Documents=documents;Registry=registry;Downloads=downloads;Media=media;Imports=imports;Library=library;MobileImports=mobileImports;Peers=peers;}
    static async Task<MobileRuntime> Open(){
        var context=global::Android.App.Application.Context;
        var root=context.FilesDir!.CanonicalPath;var profile=new SqliteProfile(Path.Combine(root,"profile"));
        var documents=new DocumentLibrary(profile,Path.Combine(root,"Documents")){PdfRasterizer=AndroidPdfRasterizer.RenderAsync};
        var downloads=await DownloadManager.OpenAsync(profile,new DownloadHttp(),startSuspended:true);
        downloads.TransferFailed+=error=>{
            // Record only stage/type, never remote query strings, paths or
            // exception messages. Inner types distinguish TLS/socket/body IO.
            var stage=error.Data["download.preparation"] as string??"unknown";
            for(int depth=0;error!=null&&depth<4;depth++,error=error.InnerException!)_ =profile.RecordAsync("downloads.prepare."+stage+"."+depth,error);
        };
        var media=new MediaDirectory(Path.Combine(root,"Media"),downloads);Directory.CreateDirectory(media.RootPath);
        var imports=new LocalMediaImport(media,profile);var library=await VideoLibrary.OpenAsync(profile,media,downloads,imports);await imports.RecoverAsync(default);var mobileImports=new MobileImportWorkspace(imports,profile.DirectoryPath);await mobileImports.Recover(library);library.Start();
        documents.Diagnostic=e=>_ =profile.RecordAsync("documents.failed",e);
        var peers=new PeerWorkspace(profile,async ct=>await AndroidPeerIdentity.OpenAsync(profile.DirectoryPath,ct),"Телефон "+global::Android.OS.Build.Model,new(library,media,documents,downloads,AndroidDownloadExecution.UserStarted),()=>MainActivity.Foreground);
        await peers.ReadAsync(default);
        var registry=new ExtensionRegistry(profile.ForExtension,grantFactory:Grants);
        foreach(var module in new[]{"media.documents","media.video","media.devices"})using(var stream=context.Assets!.Open("modules/"+module+".json")){
            var manifest=JsonSerializer.Deserialize<ExtensionManifest>(stream,new JsonSerializerOptions{PropertyNameCaseInsensitive=true})??throw new InvalidDataException("Invalid built-in manifest");
            registry.Register(manifest,module switch{"media.documents"=>new MediaHub.Extensions.Documents.Extension(),"media.video"=>new MediaHub.Extensions.Video.Extension(),_=>new GeneratedExtension.Extension()});
        }
        await registry.StartAsync();await profile.RecordAsync("android.started");return new(profile,documents,registry,downloads,media,imports,library,mobileImports,peers);
    }
    static Grant[] Grants(string owner)=>owner switch{
        "media.devices"=>[new(Right.PeerDiscover,"lan"),new(Right.PeerPair,"lan"),new(Right.PeerControl,"lan"),new(Right.Playback,"peer")],
        "media.documents"=>[new(Right.DocumentRead,"documents"),new(Right.DocumentWrite,"documents"),new(Right.FileRead,"documents"),new(Right.OpenExternalLink,"web")],
        "media.video"=>[new(Right.LibraryRead,"media"),new(Right.LibraryWrite,"media"),new(Right.FileRead,"import"),new(Right.FileRead,"media"),new(Right.FilePlan,"media"),new(Right.FileCommit,"media"),new(Right.Playback,"media"),new(Right.DownloadCreate,"local"),new(Right.DownloadControl,"local"),new(Right.OpenExternalLink,"web")],_=>[]};
}
