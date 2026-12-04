namespace MediaHub.Infrastructure;
public sealed partial class PeerNode {
    async Task<T> Remote<T>(Guid id,string method,string target,object? body,CancellationToken ct){
        var peer=await Trusted(id,ct);var lease=await Trust.AuthorizeAsync(peer.SpkiSha256,_=>true,ct);
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct,lease.Revoked);
        return await Request<T>(peer.Endpoint,peer.SpkiSha256,method,target,body,stop.Token);
    }
    public Task<PeerJob[]> RemoteJobsAsync(Guid id,CancellationToken ct=default)=>Remote<PeerJob[]>(id,"GET","/peer/v1/jobs",null,ct);
    public Task<PeerDownloadDraft> PrepareRemoteAsync(Guid id,string address,CancellationToken ct=default)=>Remote<PeerDownloadDraft>(id,"POST","/peer/v1/commands/prepare",new PeerPrepareRequest(address),ct);
    public Task<PeerDownloadPlan> PlanRemoteAsync(Guid id,Guid draft,string[] files,CancellationToken ct=default)=>Remote<PeerDownloadPlan>(id,"POST","/peer/v1/commands/plan",new PeerPlanRequest(draft,files),ct);
    public Task<PeerReceipt> EnqueueRemoteAsync(Guid id,PeerEnqueueRequest command,CancellationToken ct=default)=>Remote<PeerReceipt>(id,"POST","/peer/v1/commands/enqueue",command,ct);
    public Task<PeerReceipt> ControlRemoteAsync(Guid id,PeerControlRequest command,CancellationToken ct=default)=>Remote<PeerReceipt>(id,"POST","/peer/v1/commands/control",command,ct);
    public Task<PeerReceipt> RemoteReceiptAsync(Guid id,Guid command,CancellationToken ct=default)=>Remote<PeerReceipt>(id,"GET","/peer/v1/receipts/"+command.ToString("N"),null,ct);
}
