namespace MediaHub.Application.Contracts;

// API 1.0 application boundary. No OS paths, platform types or database handles.
public static class ServiceApi { public const int Major=1, Minor=11; }
public sealed record Fault(string Code,string Message,bool Retryable,string? Field=null);
public sealed record Result<T>(T? Value,Fault? Error) {
    public bool Success=>Error is null;
    public static Result<T> Ok(T value)=>new(value,null);
    public static Result<T> Fail(string code,string message,bool retryable=false,string? field=null)=>new(default,new(code,message,retryable,field));
}
public sealed record Command(Guid Id,string ExpectedVersion);
public sealed record RootRef(Guid Id);
public sealed record AssetRef(Guid Id,string Sha256,long Bytes);
public sealed record FileRef(RootRef Root,string OpaqueId,string Version);
public sealed record Page<T>(IReadOnlyList<T> Items,string? NextCursor);
public enum Right { LibraryRead,LibraryWrite,DownloadCreate,DownloadControl,FileRead,FilePlan,FileCommit,Playback,DocumentRead,DocumentWrite,PeerDiscover,PeerPair,PeerControl,SourceHttp,SourceBrowser,OpenExternalLink }
public sealed record Grant(Right Right,string Scope);
public interface ICapabilityScope : IAsyncDisposable {
    string ExtensionId { get; }
    bool Allows(Grant grant);
    CancellationToken Stopping { get; }
}
public interface IFeatureLifecycle {
    ValueTask StartAsync(ICapabilityScope scope,CancellationToken cancellation);
    ValueTask StopAsync(CancellationToken cancellation);
}
// Optional service API1.1. Existing1.0 scopes remain valid.
public interface IExtensionState {
    ValueTask<string?> ReadAsync(string key,CancellationToken cancellation=default);
    ValueTask WriteAsync(string key,string json,CancellationToken cancellation=default);
}
public interface IManagedCapabilityScope : ICapabilityScope {
    long Generation { get; }
    bool IsCurrent { get; }
    IExtensionState State { get; }
    Task RunAsync(Func<CancellationToken,Task> work);
    T Own<T>(T resource) where T:IAsyncDisposable;
}
public sealed record RootInfo(RootRef Root,string DisplayName,long? FreeBytes,bool Available);
public sealed record FileInfo(FileRef File,string DisplayName,long Bytes);
public interface IStorage {
    ValueTask<Result<IReadOnlyList<RootInfo>>> RootsAsync(CancellationToken cancellation);
    ValueTask<Result<Page<FileInfo>>> ListAsync(RootRef root,string? cursor,int limit,CancellationToken cancellation);
    ValueTask<Result<Stream>> OpenReadAsync(FileRef file,CancellationToken cancellation);
}
public sealed record MoveItem(FileRef Source,RootRef Target,string RelativeName,string ExpectedSha256);
public sealed record MovePlan(Guid Id,string Digest,DateTimeOffset Expires,IReadOnlyList<MoveItem> Items,IReadOnlyList<Fault> Blockers,long RequiredBytes);
public interface IFileOrganization {
    ValueTask<Result<MovePlan>> PreviewAsync(IReadOnlyList<MoveItem> moves,CancellationToken cancellation);
    ValueTask<Result<Guid>> CommitAsync(Command command,Guid planId,string digest,CancellationToken cancellation);
}
public sealed record SourceQuery(string Text,string? Cursor,int Limit);
public sealed record ReleaseRef(string SourceId,string ExternalId,string Version);
public sealed record SearchItem(ReleaseRef Release,string Title,string? Description);
public sealed record DownloadOption(string Id,string Label,long? Bytes,IReadOnlyList<string> FileIds);
public interface ISourceProvider {
    ValueTask<Result<Page<SearchItem>>> SearchAsync(SourceQuery query,CancellationToken cancellation);
    ValueTask<Result<IReadOnlyList<DownloadOption>>> OptionsAsync(ReleaseRef release,CancellationToken cancellation);
}
// Optional service API1.2: old providers stay compatible. Details return a
// versioned manifest before options may be used for a download plan.
public sealed record SourceEpisode(string ExternalId,decimal Number,string? Title);
public sealed record SourceReleaseDetails(ReleaseRef Release,string Title,string? Description,int? Year,
    IReadOnlyList<SourceEpisode> Episodes,IReadOnlyList<DownloadOption> Options,Fault? Availability);
public interface ISourceDetails {
    ValueTask<Result<SourceReleaseDetails>> GetReleaseAsync(ReleaseRef release,CancellationToken cancellation);
}
// Optional service1.11. Addresses are inert candidates, never auto-start a download.
public sealed record SourceLink(string Id,string Label,string Address);
public interface ISourceLinks { ValueTask<Result<IReadOnlyList<SourceLink>>> LinksAsync(ReleaseRef release,CancellationToken cancellation); }
public sealed record DownloadSelection(ReleaseRef Release,string OptionId,IReadOnlyList<string> FileIds,RootRef Target);
public sealed record DownloadPlan(Guid Id,string Digest,DateTimeOffset Expires,long? Bytes,IReadOnlyList<Fault> Blockers);
public enum JobState { Queued,Resolving,Downloading,Finalizing,Completed,Pausing,Paused,WaitingNetwork,WaitingStorage,Failed,Cancelling,Cancelled }
public sealed record Job(Guid Id,string Version,JobState State,long Received,long? Total,Fault? Error);
public interface IDownloads {
    ValueTask<Result<DownloadPlan>> PreviewAsync(DownloadSelection selection,CancellationToken cancellation);
    ValueTask<Result<Job>> EnqueueAsync(Command command,Guid planId,string digest,CancellationToken cancellation);
    ValueTask<Result<Job>> ControlAsync(Command command,Guid jobId,string action,CancellationToken cancellation);
    IAsyncEnumerable<Job> ObserveAsync(CancellationToken cancellation);
}
public sealed record MediaTrack(string Id,string Label,string Language);
public sealed record PlaybackState(Guid Session,long PositionMs,long? DurationMs,bool Playing,Fault? Error);
public interface IPlayback : IAsyncDisposable {
    ValueTask<Result<PlaybackState>> OpenAsync(AssetRef asset,CancellationToken cancellation);
    ValueTask<Result<PlaybackState>> SeekAsync(long positionMs,CancellationToken cancellation);
    ValueTask<Result<bool>> SetTrackAsync(string kind,string? trackId,long delayMs,CancellationToken cancellation);
    ValueTask<Result<bool>> SetPlayingAsync(bool playing,CancellationToken cancellation);
    IAsyncEnumerable<PlaybackState> ObserveAsync(CancellationToken cancellation);
}
public sealed record Locator(string Format,string Value,string Revision);
public sealed record DocumentHead(Guid Revision,string Sha256,IReadOnlyList<Guid> Parents);
public sealed record DocumentEdit(Guid Document,Guid BaseRevision,IReadOnlyList<string> Operations);
public interface IDocuments {
    ValueTask<Result<IReadOnlyList<DocumentHead>>> HeadsAsync(Guid document,CancellationToken cancellation);
    ValueTask<Result<DocumentHead>> SaveAsync(Command command,DocumentEdit edit,CancellationToken cancellation);
    ValueTask<Result<Locator>> ReflowAsync(Locator locator,double scale,CancellationToken cancellation);
}
public interface IPlatformServices {
    ValueTask<Result<RootRef>> PickRootAsync(CancellationToken cancellation);
    ValueTask<Result<bool>> ScheduleBackgroundAsync(string jobId,bool networkRequired,CancellationToken cancellation);
    ValueTask<Result<bool>> PutSecretAsync(string reference,ReadOnlyMemory<byte> secret,CancellationToken cancellation);
    ValueTask<Result<bool>> OpenBrowserAsync(Uri httpsUrl,string isolationProfile,CancellationToken cancellation);
}
public sealed record PeerInfo(Guid Id,string Name,bool Online,IReadOnlyList<Grant> Grants);
public interface IPeers {
    IAsyncEnumerable<PeerInfo> DiscoverAsync(CancellationToken cancellation);
    ValueTask<Result<Guid>> BeginPairAsync(string invitation,CancellationToken cancellation);
    ValueTask<Result<bool>> ConfirmPairAsync(Guid claim,IReadOnlyList<Grant> grants,CancellationToken cancellation);
    ValueTask<Result<bool>> RevokeAsync(Guid peer,CancellationToken cancellation);
}
