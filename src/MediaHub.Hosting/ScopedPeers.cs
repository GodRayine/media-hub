using MediaHub.Application.Contracts;
namespace MediaHub.Hosting;

public sealed class ScopedPeers(IManagedCapabilityScope scope,IPeerWorkspace service) : IPeerWorkspace {
    async ValueTask<Result<T>> Run<T>(Right right,Func<CancellationToken,ValueTask<Result<T>>> work,CancellationToken ct){
        if(!scope.Allows(new(right,"lan")))return Result<T>.Fail("permission-denied","Нет доступа к устройствам.");Result<T>? result=null;
        try{await scope.RunAsync(async stop=>{using var linked=CancellationTokenSource.CreateLinkedTokenSource(stop,ct);result=await work(linked.Token);});return scope.IsCurrent?result!:Result<T>.Fail("module-unavailable","Расширение отключено.");}catch(OperationCanceledException){return Result<T>.Fail("cancelled","Действие отменено.",true);}
    }
    public ValueTask<Result<DeviceWorkspaceState>> ReadAsync(CancellationToken ct)=>Run(Right.PeerDiscover,service.ReadAsync,ct);
    public ValueTask<Result<DeviceInvitation>> InviteAsync(CancellationToken ct)=>Run(Right.PeerPair,service.InviteAsync,ct);
    public ValueTask<Result<bool>> CancelInvitationAsync(CancellationToken ct)=>Run(Right.PeerPair,service.CancelInvitationAsync,ct);
    public ValueTask<Result<Guid>> ClaimAsync(string invitation,DevicePermissions offered,CancellationToken ct)=>Run(Right.PeerPair,c=>service.ClaimAsync(invitation,offered,c),ct);
    public ValueTask<Result<bool>> RefreshClaimAsync(Guid id,CancellationToken ct)=>Run(Right.PeerPair,c=>service.RefreshClaimAsync(id,c),ct);
    public ValueTask<Result<bool>> ConfirmAsync(Guid id,DevicePermissions offered,DevicePermissions accepted,CancellationToken ct)=>Run(Right.PeerPair,c=>service.ConfirmAsync(id,offered,accepted,c),ct);
    public ValueTask<Result<bool>> PermissionsAsync(Guid id,DevicePermissions permissions,CancellationToken ct)=>Run(Right.PeerControl,c=>service.PermissionsAsync(id,permissions,c),ct);
    public ValueTask<Result<bool>> RevokeAsync(Guid id,CancellationToken ct)=>Run(Right.PeerControl,c=>service.RevokeAsync(id,c),ct);
    public ValueTask<Result<bool>> ExchangeAsync(Guid id,CancellationToken ct)=>Run(Right.PeerControl,c=>service.ExchangeAsync(id,c),ct);
    public ValueTask<Result<bool>> EndpointAsync(Guid id,string endpoint,CancellationToken ct)=>Run(Right.PeerControl,c=>service.EndpointAsync(id,endpoint,c),ct);
    public ValueTask<Result<DeviceRoot[]>> RootsAsync(Guid id,CancellationToken ct)=>Run(Right.PeerControl,c=>service.RootsAsync(id,c),ct);
    public ValueTask<Result<DeviceFilePage>> FilesAsync(Guid id,string root,string? cursor,CancellationToken ct)=>Run(Right.PeerControl,c=>service.FilesAsync(id,root,cursor,c),ct);
    public ValueTask<Result<DeviceCopy>> CopyAsync(Guid id,DeviceFile file,Action<long,long>? progress,CancellationToken ct)=>Run(Right.PeerControl,c=>service.CopyAsync(id,file,progress,c),ct);
    public ValueTask<Result<DeviceJob[]>> JobsAsync(Guid id,CancellationToken ct)=>Run(Right.PeerControl,c=>service.JobsAsync(id,c),ct);
    public ValueTask<Result<DeviceDownloadDraft>> PrepareAsync(Guid id,string address,CancellationToken ct)=>Run(Right.PeerControl,c=>service.PrepareAsync(id,address,c),ct);
    public ValueTask<Result<DeviceDownloadPlan>> PlanAsync(Guid id,Guid draft,string[] files,CancellationToken ct)=>Run(Right.PeerControl,c=>service.PlanAsync(id,draft,files,c),ct);
    public ValueTask<Result<DeviceReceipt>> EnqueueAsync(Guid id,DeviceEnqueue command,CancellationToken ct)=>Run(Right.PeerControl,c=>service.EnqueueAsync(id,command,c),ct);
    public ValueTask<Result<DeviceReceipt>> ControlAsync(Guid id,DeviceControl command,CancellationToken ct)=>Run(Right.PeerControl,c=>service.ControlAsync(id,command,c),ct);
    public ValueTask<Result<DeviceReceipt>> ReceiptAsync(Guid id,Guid command,CancellationToken ct)=>Run(Right.PeerControl,c=>service.ReceiptAsync(id,command,c),ct);
    public ValueTask<Result<DeviceConflict[]>> ConflictsAsync(CancellationToken ct)=>Run(Right.PeerControl,service.ConflictsAsync,ct);
    public ValueTask<Result<bool>> ResolveAsync(DeviceConflict conflict,Guid choice,CancellationToken ct)=>Run(Right.PeerControl,c=>service.ResolveAsync(conflict,choice,c),ct);
}
