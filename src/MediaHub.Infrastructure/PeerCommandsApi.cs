using System.Globalization;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure.Downloads;
namespace MediaHub.Infrastructure;

public sealed record PeerJob(Guid Id,string Version,string State,string Received,string? Total,string Title,string? Error);
public sealed record PeerReceipt(Guid Command,string Kind,string Digest,PeerJob Job,DateTimeOffset Completed);
public sealed record PeerDownloadFile(string Id,string Name,string Bytes);
public sealed record PeerDownloadDraft(Guid Draft,string Title,PeerDownloadFile[] Files);
public sealed record PeerDownloadPlan(Guid Plan,string Digest,DateTimeOffset Expires,string? Bytes,string[] Blockers);
public sealed record PeerPrepareRequest(string Address);
public sealed record PeerPlanRequest(Guid Draft,string[] Files);
public sealed record PeerEnqueueRequest(Guid Command,Guid Plan,string Digest);
public sealed record PeerControlRequest(Guid Command,Guid Job,string ExpectedVersion,string Action);

internal sealed class PeerCommandsApi(PeerTrustStore trust,PeerHostServices services) {
    sealed record Owner(Guid Peer,string Pin,long Version,DateTimeOffset Expires);
    readonly Dictionary<Guid,Owner> drafts=[],plans=[];
    readonly object gate=new();
    static PeerJob Wire(Job job,string title="")=>new(job.Id,job.Version,job.State.ToString(),job.Received.ToString(CultureInfo.InvariantCulture),job.Total?.ToString(CultureInfo.InvariantCulture),title,job.Error?.Code);
    static PeerReceipt Wire(PeerCommandReceipt receipt)=>new(receipt.Command,receipt.Kind,receipt.Digest,Wire(receipt.Result),receipt.Completed);
    void Remember(Dictionary<Guid,Owner> entries,Guid id,PeerAccessLease lease,DateTimeOffset expiry){lock(gate){foreach(var key in entries.Where(p=>p.Value.Expires<=DateTimeOffset.UtcNow).Select(p=>p.Key).ToArray())entries.Remove(key);if(entries.Count>=64)throw new SyncProtocolException("quota-exceeded");entries[id]=new(lease.Peer.DeviceId,lease.Peer.SpkiSha256,lease.Peer.Version,expiry);}}
    void Check(Dictionary<Guid,Owner> entries,Guid id,PeerAccessLease lease){lock(gate){if(!entries.TryGetValue(id,out var owner)||owner.Peer!=lease.Peer.DeviceId||owner.Pin!=lease.Peer.SpkiSha256||owner.Version!=lease.Peer.Version||owner.Expires<=DateTimeOffset.UtcNow)throw new SyncProtocolException("stale-plan");}}
    public async Task<PeerHttpResponse> HandleAsync(PeerHttpRequest request,CancellationToken ct){
        bool read=request.Method=="GET"&&request.Target=="/peer/v1/jobs";
        var access=await trust.AuthorizeAsync(request.RemoteSpki,g=>read?g.DownloadRead:g.DownloadControl,ct);
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct,access.Revoked);ct=stop.Token;
        if(read){var jobs=await services.Downloads.ListAsync(ct);if(!jobs.Success)throw new SyncProtocolException(jobs.Error!.Code);return Response(jobs.Value!.Select(j=>Wire(j.Job,j.Title)).ToArray());}
        const string prefix="/peer/v1/receipts/";
        if(request.Method=="GET"&&request.Target.StartsWith(prefix,StringComparison.Ordinal)&&Guid.TryParseExact(request.Target[prefix.Length..],"N",out var id)){
            var receipt=await services.Downloads.PeerReceiptAsync(access,id,ct)??throw new SyncProtocolException("not-found");return Response(Wire(receipt));
        }
        if(request.Method!="POST")throw new SyncProtocolException("not-found");
        switch(request.Target){
            case "/peer/v1/commands/prepare":{
                var input=PeerHttp.Json<PeerPrepareRequest>(request.Body);if(input.Address==null||input.Address.Length>8192)throw new SyncProtocolException("invalid-input");
                var result=await services.Downloads.PrepareAsync(new(Address:input.Address),ct);if(!result.Success)throw new SyncProtocolException(result.Error!.Code);
                var draft=result.Value!;Remember(drafts,draft.Id,access,DateTimeOffset.UtcNow.AddMinutes(5));return Response(new PeerDownloadDraft(draft.Id,draft.Title,draft.Files.Select(f=>new PeerDownloadFile(f.Id,f.Name,f.Bytes.ToString(CultureInfo.InvariantCulture))).ToArray()));
            }
            case "/peer/v1/commands/plan":{
                var input=PeerHttp.Json<PeerPlanRequest>(request.Body);if(input.Files==null||input.Files.Length is <1 or >1000)throw new SyncProtocolException("invalid-input");Check(drafts,input.Draft,access);
                var root=await services.Media.DownloadTargetAsync(null,ct);if(!root.Success)throw new SyncProtocolException(root.Error!.Code);
                var result=await services.Downloads.PlanAsync(input.Draft,input.Files,root.Value!.Root,ct);if(!result.Success)throw new SyncProtocolException(result.Error!.Code);
                var plan=result.Value!;Remember(plans,plan.Id,access,plan.Expires);return Response(new PeerDownloadPlan(plan.Id,plan.Digest,plan.Expires,plan.Bytes?.ToString(CultureInfo.InvariantCulture),plan.Blockers.Select(b=>b.Code).ToArray()));
            }
            case "/peer/v1/commands/enqueue":{
                var input=PeerHttp.Json<PeerEnqueueRequest>(request.Body);
                bool fresh=await services.Downloads.PeerReceiptAsync(access,input.Command,ct)==null;if(fresh)Check(plans,input.Plan,access);
                var receipt=await services.Downloads.PeerEnqueueAsync(access,new(input.Command,""),input.Plan,input.Digest,ct);if(fresh)services.RemoteDownloadStarted?.Invoke();return Response(Wire(receipt));
            }
            case "/peer/v1/commands/control":{
                var input=PeerHttp.Json<PeerControlRequest>(request.Body);bool fresh=await services.Downloads.PeerReceiptAsync(access,input.Command,ct)==null;var receipt=await services.Downloads.PeerControlAsync(access,new(input.Command,input.ExpectedVersion),input.Job,input.Action,ct);if(fresh&&input.Action=="resume")services.RemoteDownloadStarted?.Invoke();return Response(Wire(receipt));
            }
            default:throw new SyncProtocolException("not-found");
        }
        PeerHttpResponse Response<T>(T value){ct.ThrowIfCancellationRequested();return PeerHttpResponse.Json(200,value) with{Revoked=access.Revoked};}
    }
}
