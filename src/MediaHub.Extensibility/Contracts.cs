namespace MediaHub.Extensibility;

public static class ExtensionApi { public const int Major = 1; public const int Minor = 11; }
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
public sealed record SectionContribution(string Id, string Title, string Icon, int Order = 100);
public sealed record NavigationContribution(string Id, string SectionId, string PageId, string Title, int Order = 100);
public enum PageLayout { Document, Workspace }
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
public sealed record ExtensionStatus(string Id, string Name, string Version, bool RequestedEnabled, bool Active, string? Reason);
