namespace MediaHub.Extensibility;

public static class ExtensionApi { public const int Major = 1; public const int Minor = 15; }
public sealed record ExtensionManifest {
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Version { get; init; }
    public int ApiMajor { get; init; } = ExtensionApi.Major;
    public int MinApiMinor { get; init; }
    public required string Assembly { get; init; }
    public required string EntryType { get; init; }
    public string[] Dependencies { get; init; } = [];
    public string[] Platforms { get; init; } = ["windows", "linux"];
    public string License { get; init; } = "GPL-3.0-only";
    public string Trust { get; init; } = "trusted-dotnet";
}
public interface IExtension { void Register(IExtensionRegistrar registrar); }
public interface IExtensionRegistrar {
    void AddSection(SectionContribution section);
    void AddNavigation(NavigationContribution navigation);
    void AddPage(PageContribution page);
    void AddAction(ActionContribution action);
}
// Optional UI1.15. Register a provider factory; scripts/network are not run by Register.
public interface ISourceExtensionRegistrar : IExtensionRegistrar { void AddSource(SourceContribution source); }
public sealed record SourceContribution(string Id,Func<MediaHub.Application.Contracts.IManagedCapabilityScope,MediaHub.Application.Contracts.ISourceProvider> Create);
// Read-only package resources, scoped to this owner and generation; no paths/URLs.
public interface IExtensionAssetContext : IScopedExtensionContext {
    ValueTask<MediaHub.Application.Contracts.Result<byte[]>> ReadAssetAsync(string key,CancellationToken cancellation);
}
public sealed record SectionContribution(string Id, string Title, string Icon, int Order = 100) { public Func<IExtensionContext,ViewNode>? Sidebar { get; init; } }
public sealed record NavigationContribution(string Id, string SectionId, string PageId, string Title, int Order = 100);
public enum PageLayout { Document, Workspace, Dialog }
public sealed record PageContribution(string Id, string SectionId, string Title, Func<IExtensionContext, ViewNode> Build) {
    public PageLayout Layout { get; init; } = PageLayout.Document;
}
public sealed record ActionContribution(string Id, string Slot, string Title,
    Action<IExtensionContext, IReadOnlyDictionary<string,string>> Execute,
    Func<IReadOnlyDictionary<string,string>, bool>? IsAvailable = null, string Style = "secondary", int Order = 100);
public interface IExtensionContext {
    bool Compact { get; }
    string Search { get; }
    IReadOnlyDictionary<string,string> Arguments { get; }
    void Navigate(string pageId, IReadOnlyDictionary<string,string>? arguments = null);
    void Refresh();
    void ShowDialog(string title, ViewNode content);
    void CloseDialog();
    void Notify(string message);
}
// Optional UI API1.2, no OS handles or unscoped service locator.
public interface IScopedExtensionContext : IExtensionContext {
    MediaHub.Application.Contracts.IManagedCapabilityScope Scope { get; }
}
// Optional UI API1.3. Updates run on the UI dispatcher only while this generation
// is active. Source access is independently authorized by the scoped broker.
public interface ISourceExtensionContext : IScopedExtensionContext {
    MediaHub.Application.Contracts.ISourceProvider GetSource(string sourceId);
    void Post(Action update);
}
// Optional UI API1.4. Download jobs are host-owned, independent of UI generation.
public interface IDownloadExtensionContext : ISourceExtensionContext {
    MediaHub.Application.Contracts.IDownloadWorkspace? Downloads { get; }
    string CurrentPage { get; }
    ValueTask<MediaHub.Application.Contracts.Result<MediaHub.Application.Contracts.RootInfo>> PickDownloadRootAsync(CancellationToken cancellation);
}
// Optional UI API1.7: explicit HTTP/HTTPS launch in the user's system browser.
public interface IExternalLinkContext : IExtensionContext { void OpenExternal(string address); }
// Optional UI1.13: native reader stays in the host; document functions remain a module.
public interface IDocumentContext : ISourceExtensionContext {
    MediaHub.Application.Contracts.IDocumentWorkspace? Documents { get; }
    ValueTask<MediaHub.Application.Contracts.Result<MediaHub.Application.Contracts.DocumentCandidate>> PickDocumentAsync(CancellationToken cancellation);
}
// Optional UI1.14. Peer configuration and transport stay behind a scoped port.
public interface IPeerContext : ISourceExtensionContext {
    MediaHub.Application.Contracts.IPeerWorkspace? Peers {get;}
    void PlayRemote(Guid peer,MediaHub.Application.Contracts.DeviceFile file);
}
// Optional UI API1.8: host-owned physical media directory, separate from OS Downloads.
public interface IMediaDirectoryContext : IDownloadExtensionContext {
    MediaHub.Application.Contracts.IMediaDirectory? MediaDirectory { get; }
}
// Optional UI API1.9. The host mints the opaque source only after an in-app choice.
public interface IMediaImportContext : IMediaDirectoryContext {
    MediaHub.Application.Contracts.ILocalMediaImport? Imports { get; }
    ValueTask<MediaHub.Application.Contracts.Result<MediaHub.Application.Contracts.ImportSource>> PickImportSourceAsync(CancellationToken cancellation);
}
public interface ILibraryContext : IMediaImportContext {
    MediaHub.Application.Contracts.IVideoLibrary? Library { get; }
    ValueTask<MediaHub.Application.Contracts.Result<MediaHub.Application.Contracts.LibraryVideo>> PickCoverAsync(Guid video,string version,CancellationToken cancellation);
    ValueTask<MediaHub.Application.Contracts.Result<MediaHub.Application.Contracts.LibraryVideo>> PickRelinkAsync(Guid video,string version,CancellationToken cancellation);
}
public sealed record Registered<T>(string OwnerId, T Contribution);
// Optional UI API1.12. UUID/version-scoped bookmark actions, no file handles.
public interface IPlaybackLibraryContext : ILibraryContext {
    ValueTask<MediaHub.Application.Contracts.Result<bool>> SetWatchStateAsync(Guid video,string version,bool watched,bool reset,CancellationToken cancellation);
}
public sealed record ExtensionStatus(string Id, string Name, string Version, bool RequestedEnabled, bool Active, string? Reason);
