using System.Security.Cryptography;
using System.Text;
using MediaHub.Application.Contracts;
namespace MediaHub.Infrastructure.Downloads;

internal sealed record PeerCommandReceipt(Guid Command,string Kind,string Digest,Guid Peer,string Pin,Job Result,DateTimeOffset Completed);
public sealed partial class DownloadManager {
    static string PeerKey(Guid peer,string pin,Guid command)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(peer.ToString("N")+":"+pin+":"+command.ToString("N"))));
    PeerCommandReceipt? LookupPeerReceipt(PeerAccessLease access,Guid command,string? digest=null){
        access.Revoked.ThrowIfCancellationRequested();
        var stored=state.PeerReceipts.GetValueOrDefault(PeerKey(access.Peer.DeviceId,access.Peer.SpkiSha256,command));
        if(stored!=null&&digest!=null&&stored.Digest!=digest)throw new SyncProtocolException("command-id-reused");return stored;
    }
    internal async Task<PeerCommandReceipt?> PeerReceiptAsync(PeerAccessLease access,Guid command,CancellationToken ct){await gate.WaitAsync(ct);try{return LookupPeerReceipt(access,command);}finally{gate.Release();}}
    internal async Task<PeerCommandReceipt> PeerEnqueueAsync(PeerAccessLease access,Command command,Guid plan,string digest,CancellationToken ct){
        string payload=SyncWire.Hash(Encoding.UTF8.GetBytes(SyncWire.Json(new{kind="enqueue",command.Id,command.ExpectedVersion,plan,digest})));
        if(command.Id==Guid.Empty||command.ExpectedVersion!="")throw new SyncProtocolException("invalid-command");
        var receipt=new PeerCommandReceipt(command.Id,"enqueue",payload,access.Peer.DeviceId,access.Peer.SpkiSha256,new(Guid.Empty,"",JobState.Queued,0,null,null),DateTimeOffset.UtcNow);
        // Local and remote command UUID namespaces cannot collide.
        var local=new Command(new Guid(Convert.FromHexString(PeerKey(access.Peer.DeviceId,access.Peer.SpkiSha256,command.Id)).AsSpan(0,16)),command.ExpectedVersion);
        var result=await EnqueueCore(local,plan,digest,access,receipt,ct);
        if(!result.Success)throw new SyncProtocolException(result.Error!.Code);
        return await PeerReceiptAsync(access,command.Id,ct)??throw new SyncProtocolException("receipt-unavailable");
    }
    internal async Task<PeerCommandReceipt> PeerControlAsync(PeerAccessLease access,Command command,Guid job,string action,CancellationToken ct){
        if(command.Id==Guid.Empty||command.ExpectedVersion.Length is <1 or >64||action is not ("pause" or "resume" or "cancel"))throw new SyncProtocolException("invalid-command");
        string digest=SyncWire.Hash(Encoding.UTF8.GetBytes(SyncWire.Json(new{kind="control",command.Id,command.ExpectedVersion,job,action})));
        var receipt=new PeerCommandReceipt(command.Id,"control",digest,access.Peer.DeviceId,access.Peer.SpkiSha256,new(Guid.Empty,"",JobState.Queued,0,null,null),DateTimeOffset.UtcNow);
        var result=await ControlCore(command,job,action,access,receipt,ct);
        if(!result.Success)throw new SyncProtocolException(result.Error!.Code);
        return await PeerReceiptAsync(access,command.Id,ct)??throw new SyncProtocolException("receipt-unavailable");
    }
}
