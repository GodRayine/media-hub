using System.Security.Cryptography;
using System.Text.Json;
namespace MediaHub.Infrastructure;

public sealed record PeerGrants(string[] ReadDatasets,string[] WriteDatasets,string[] BrowseRoots,string[] ReadRoots,bool DownloadRead=false,bool DownloadControl=false){
    public static PeerGrants None=>new([],[],[],[]);
    internal void Validate(){
        foreach(var list in new[]{ReadDatasets,WriteDatasets})if(list==null||list.Length>4||list.Distinct().Count()!=list.Length||list.Any(s=>!SyncWire.Datasets.Contains(s)))throw new SyncProtocolException("invalid-grants");
        foreach(var list in new[]{BrowseRoots,ReadRoots})if(list==null||list.Length>64||list.Distinct().Count()!=list.Length||list.Any(s=>!Guid.TryParseExact(s,"N",out var id)||id==Guid.Empty))throw new SyncProtocolException("invalid-root-grant");
    }
    internal PeerGrants Copy()=>new(ReadDatasets.ToArray(),WriteDatasets.ToArray(),BrowseRoots.ToArray(),ReadRoots.ToArray(),DownloadRead,DownloadControl);
}
public sealed record PeerTrust(Guid DeviceId,string SpkiSha256,string Name,string Endpoint,Guid ClaimId,
    string State,PeerGrants GrantedToPeer,PeerGrants GrantedByPeer,bool LocalConfirmed,bool RemoteConfirmed,
    DateTimeOffset ExpiresUtc,string Transcript,long Version,PairAudit? Audit=null);
public sealed record PairAudit(Guid WindowId,string NonceA,string NonceB,string PairingEndpoint="",bool Client=false);
internal sealed record PeerTrustState(string OwnerSpki,PeerTrust[] Peers);

public sealed class PeerTrustStore : IAsyncDisposable {
    readonly SqliteProfile profile;readonly IPeerIdentity identity;readonly SemaphoreSlim gate=new(1,1);
    readonly Dictionary<string,CancellationTokenSource> leases=new(StringComparer.Ordinal);
    public PeerTrustStore(SqliteProfile profile,IPeerIdentity identity){this.profile=profile;this.identity=identity;}
    async Task<PeerTrustState> Read(CancellationToken ct){
        var json=await profile.ReadPeersAsync(!identity.Persistent,ct);if(json==null)return new(identity.SpkiSha256,[]);if(json.Length>4*1024*1024)throw new SyncProtocolException("peer-store-quota");
        var state=JsonSerializer.Deserialize<PeerTrustState>(json)??throw new SyncProtocolException("invalid-peer-store");if(state.OwnerSpki!=identity.SpkiSha256)throw new PeerIdentityUnavailableException("trust-identity-mismatch");if(state.Peers.Length>128||state.Peers.Select(p=>p.DeviceId).Distinct().Count()!=state.Peers.Length||state.Peers.Select(p=>p.SpkiSha256).Distinct().Count()!=state.Peers.Length)throw new SyncProtocolException("invalid-peer-store");return state;
    }
    internal async Task<PeerTrust> Update(Guid device,Func<PeerTrust?,PeerTrust> mutate,CancellationToken ct){
        await gate.WaitAsync(ct);try{var state=await Read(ct);var before=state.Peers.SingleOrDefault(p=>p.DeviceId==device);var next=mutate(before);next.GrantedByPeer.Validate();next.GrantedToPeer.Validate();if(next.DeviceId!=device||device==Guid.Empty||!PeerCertificates.IsPin(next.SpkiSha256)||next.Name.Length>120||next.Name.Any(char.IsControl)||state.Peers.Any(p=>p.DeviceId!=device&&p.SpkiSha256==next.SpkiSha256))throw new SyncProtocolException("invalid-peer-trust");
            if(before!=null&&before.SpkiSha256!=next.SpkiSha256&&before.State!="revoked")throw new SyncProtocolException("peer-key-change-requires-revocation");next=next with{Version=checked((before?.Version??0)+1),GrantedToPeer=next.GrantedToPeer.Copy(),GrantedByPeer=next.GrantedByPeer.Copy()};var all=state.Peers.Where(p=>p.DeviceId!=device).Append(next).ToArray();if(all.Length>128)throw new SyncProtocolException("peer-quota");
            await profile.WritePeersAsync(JsonSerializer.Serialize(new PeerTrustState(identity.SpkiSha256,all)),state,!identity.Persistent,ct);
            CancelLease(next.SpkiSha256);return Clone(next);
        }finally{gate.Release();}
    }
    static PeerTrust Clone(PeerTrust peer)=>peer with{GrantedToPeer=peer.GrantedToPeer.Copy(),GrantedByPeer=peer.GrantedByPeer.Copy()};
    public async Task<PeerTrust[]> ListAsync(CancellationToken ct=default){await gate.WaitAsync(ct);try{return (await Read(ct)).Peers.Select(Clone).ToArray();}finally{gate.Release();}}
    public async Task<bool> IsTrustedAsync(string pin,CancellationToken ct=default)=>(await ListAsync(ct)).Any(p=>p.SpkiSha256==pin&&p.State=="trusted"&&p.LocalConfirmed&&p.RemoteConfirmed);
    public Task<PeerTrust> RevokeAsync(Guid peer,CancellationToken ct=default)=>Update(peer,old=>(old??throw new SyncProtocolException("peer-not-found")) with{State="revoked",GrantedToPeer=PeerGrants.None},ct);
    public Task<PeerTrust> SetGrantsAsync(Guid peer,PeerGrants grants,CancellationToken ct=default)=>Update(peer,old=>old is {State:"trusted"}?old with{GrantedToPeer=grants}:throw new SyncProtocolException("peer-not-trusted"),ct);
    public async Task<PeerAccessLease> AuthorizeAsync(string pin,Func<PeerGrants,bool> allow,CancellationToken ct=default){
        await gate.WaitAsync(ct);try{var peer=(await Read(ct)).Peers.SingleOrDefault(p=>p.SpkiSha256==pin);if(peer is not {State:"trusted",LocalConfirmed:true,RemoteConfirmed:true})throw new SyncProtocolException("unauthenticated");if(!allow(peer.GrantedToPeer))throw new SyncProtocolException("grant-denied");if(!leases.TryGetValue(pin,out var source))leases[pin]=source=new();return new(Clone(peer),source.Token,identity.Persistent,identity.SpkiSha256);}finally{gate.Release();}
    }
    void CancelLease(string pin){if(leases.Remove(pin,out var source)){source.Cancel();source.Dispose();}}
    // Only the short final filesystem publication runs under this gate. Hashing,
    // network I/O and staging must finish first so revocation stays responsive.
    internal async Task CommitAsync(PeerAccessLease access,Action publish,CancellationToken ct){
        await gate.WaitAsync(ct);try{
            access.Revoked.ThrowIfCancellationRequested();var current=(await Read(ct)).Peers.SingleOrDefault(p=>p.DeviceId==access.Peer.DeviceId&&p.SpkiSha256==access.Peer.SpkiSha256);
            if(current is not {State:"trusted",LocalConfirmed:true,RemoteConfirmed:true}||current.Version!=access.Peer.Version)throw new SyncProtocolException("grant-denied");
            ct.ThrowIfCancellationRequested();publish();
        }finally{gate.Release();}
    }
    public async ValueTask DisposeAsync(){await gate.WaitAsync();try{foreach(var source in leases.Values){source.Cancel();source.Dispose();}leases.Clear();}finally{gate.Release();}}
}
public sealed record PeerAccessLease(PeerTrust Peer,CancellationToken Revoked,bool Persistent,string OwnerSpki);

public sealed partial class SqliteProfile {
    string PeerTable(bool temporary){if(!temporary)return "peer_state";Execute("CREATE TEMP TABLE IF NOT EXISTS peer_session_state(id INTEGER PRIMARY KEY CHECK(id=1),json TEXT NOT NULL)");return "peer_session_state";}
    internal Task<string?> ReadPeersAsync(bool temporary,CancellationToken ct)=>Submit(()=>{using var c=db.CreateCommand();c.CommandText="SELECT json FROM "+PeerTable(temporary)+" WHERE id=1";return c.ExecuteScalar() as string;},ct);
    internal Task WritePeersAsync(string json,PeerTrustState expected,bool temporary,CancellationToken ct)=>Submit(()=>{
        var table=PeerTable(temporary);
        if(System.Text.Encoding.UTF8.GetByteCount(json)>4*1024*1024)throw new SyncProtocolException("peer-store-quota");using var tx=db.BeginTransaction();using var c=db.CreateCommand();c.Transaction=tx;c.CommandText="SELECT json FROM "+table+" WHERE id=1";var before=c.ExecuteScalar() as string;
        var old=before==null?new PeerTrustState(expected.OwnerSpki,[]):JsonSerializer.Deserialize<PeerTrustState>(before)!;if(SyncWire.Json(old)!=SyncWire.Json(expected))throw new SyncProtocolException("peer-store-conflict");
        c.CommandText="INSERT INTO "+table+" VALUES(1,$j) ON CONFLICT(id) DO UPDATE SET json=$j";c.Parameters.AddWithValue("$j",json);c.ExecuteNonQuery();ct.ThrowIfCancellationRequested();tx.Commit();return true;
    },ct);
    void ValidatePeerAuthorization(Microsoft.Data.Sqlite.SqliteTransaction tx,PeerAccessLease access,Func<PeerGrants,bool> allow){
        access.Revoked.ThrowIfCancellationRequested();using var c=SyncCommand("SELECT json FROM "+(access.Persistent?"peer_state":"temp.peer_session_state")+" WHERE id=1",tx);var json=c.ExecuteScalar() as string;var state=json==null?null:JsonSerializer.Deserialize<PeerTrustState>(json);var current=state?.Peers.SingleOrDefault(p=>p.DeviceId==access.Peer.DeviceId&&p.SpkiSha256==access.Peer.SpkiSha256);
        if(state?.OwnerSpki!=access.OwnerSpki||current is not {State:"trusted",LocalConfirmed:true,RemoteConfirmed:true})throw new SyncProtocolException("unauthenticated");if(current.Version!=access.Peer.Version||!allow(current.GrantedToPeer))throw new SyncProtocolException("grant-denied");
    }
}
