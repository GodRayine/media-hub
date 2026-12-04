using MediaHub.Extensibility;
namespace MediaHub.Extensions.Video;

// One package, one registration transaction; features keep their own UI state.
public sealed class Extension : IExtension {
    readonly LibraryFeature library=new();
    readonly PlaybackFeature playback=new();
    readonly OrganizationFeature organization=new();
    readonly SitesFeature sites=new();
    readonly DownloadsFeature downloads=new();
    public void Register(IExtensionRegistrar registrar){
        registrar.AddSection(new("media.video:section","Видео","movie",10){Sidebar=library.Navigation});
        library.Register(registrar);playback.Register(registrar);
        organization.Register(registrar);sites.Register(registrar);downloads.Register(registrar);
    }
}
