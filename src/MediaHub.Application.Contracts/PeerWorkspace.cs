namespace MediaHub.Application.Contracts;

// Optional service1.10. Only opaque root/file identities cross the module
// boundary. The host owns protected keys, network connections and local paths.
public sealed record DevicePermissions(string[] ReadDatasets,string[] WriteDatasets,string[] BrowseRoots,string[] ReadRoots,bool DownloadRead=false,bool DownloadControl=false){public static DevicePermissions None=>new([],[],[],[]);}
public sealed record DeviceRoot(string Id,string Name,string Kind);
public sealed record DeviceFile(string Root,string Sha256,string Bytes,string Name,string Format,Guid Document=default,Guid Revision=default);
public sealed record DeviceFilePage(DeviceFile[] Files,string? Cursor);
public sealed record DeviceEntry(Guid Id,string Name,string Endpoint,string Fingerprint,string State,DevicePermissions Granted,DevicePermissions Received,bool LocalConfirmed,bool RemoteConfirmed,bool Client,DateTimeOffset Expires,string Exchange,DateTimeOffset? LastSuccess);
public sealed record DeviceNearby(string Name,string Endpoint);
public sealed record DeviceWorkspaceState(bool Available,string Status,string Endpoint,bool Persistent,DeviceRoot[] OwnRoots,DeviceEntry[] Devices,DeviceNearby[] Nearby);
public sealed record DeviceInvitation(string Value,DateTimeOffset Expires);
public sealed record DeviceCopy(string Kind,Guid Item);
public sealed record DeviceJob(Guid Id,string Version,string State,string Received,string? Total,string Title,string? Error);
public sealed record DeviceReceipt(Guid Command,string Kind,string Digest,DeviceJob Job,DateTimeOffset Completed);
public sealed record DeviceDownloadFile(string Id,string Name,string Bytes);
public sealed record DeviceDownloadDraft(Guid Draft,string Title,DeviceDownloadFile[] Files);
public sealed record DeviceDownloadPlan(Guid Plan,string Digest,DateTimeOffset Expires,string? Bytes,string[] Blockers);
public sealed record DeviceEnqueue(Guid Command,Guid Plan,string Digest);
public sealed record DeviceControl(Guid Command,Guid Job,string ExpectedVersion,string Action);
public sealed record DeviceConflictOption(Guid Id,string Summary,bool Current);
public sealed record DeviceConflict(string Dataset,string Kind,string Entity,string Version,DeviceConflictOption[] Options);
public interface IPeerWorkspace {
    ValueTask<Result<DeviceWorkspaceState>> ReadAsync(CancellationToken ct);
    ValueTask<Result<DeviceInvitation>> InviteAsync(CancellationToken ct);
    ValueTask<Result<bool>> CancelInvitationAsync(CancellationToken ct);
    ValueTask<Result<Guid>> ClaimAsync(string invitation,DevicePermissions offered,CancellationToken ct);
    ValueTask<Result<bool>> RefreshClaimAsync(Guid peer,CancellationToken ct);
    ValueTask<Result<bool>> ConfirmAsync(Guid peer,DevicePermissions offered,DevicePermissions accepted,CancellationToken ct);
    ValueTask<Result<bool>> PermissionsAsync(Guid peer,DevicePermissions permissions,CancellationToken ct);
    ValueTask<Result<bool>> RevokeAsync(Guid peer,CancellationToken ct);
    ValueTask<Result<bool>> ExchangeAsync(Guid peer,CancellationToken ct);
    ValueTask<Result<bool>> EndpointAsync(Guid peer,string endpoint,CancellationToken ct);
    ValueTask<Result<DeviceRoot[]>> RootsAsync(Guid peer,CancellationToken ct);
    ValueTask<Result<DeviceFilePage>> FilesAsync(Guid peer,string root,string? cursor,CancellationToken ct);
    ValueTask<Result<DeviceCopy>> CopyAsync(Guid peer,DeviceFile file,Action<long,long>? progress,CancellationToken ct);
    ValueTask<Result<DeviceJob[]>> JobsAsync(Guid peer,CancellationToken ct);
    ValueTask<Result<DeviceDownloadDraft>> PrepareAsync(Guid peer,string address,CancellationToken ct);
    ValueTask<Result<DeviceDownloadPlan>> PlanAsync(Guid peer,Guid draft,string[] selected,CancellationToken ct);
    ValueTask<Result<DeviceReceipt>> EnqueueAsync(Guid peer,DeviceEnqueue command,CancellationToken ct);
    ValueTask<Result<DeviceReceipt>> ControlAsync(Guid peer,DeviceControl command,CancellationToken ct);
    ValueTask<Result<DeviceReceipt>> ReceiptAsync(Guid peer,Guid command,CancellationToken ct);
    ValueTask<Result<DeviceConflict[]>> ConflictsAsync(CancellationToken ct);
    ValueTask<Result<bool>> ResolveAsync(DeviceConflict conflict,Guid choice,CancellationToken ct);
}
