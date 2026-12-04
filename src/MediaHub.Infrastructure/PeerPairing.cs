using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
namespace MediaHub.Infrastructure;

public sealed record PairClaim(Guid WindowId,string NonceA,string NonceB,string Secret,Guid DeviceId,string Name,string Endpoint,PeerGrants OfferedGrants){public override string ToString()=>"[redacted pairing claim]";}
public sealed record PairStatus(Guid ClaimId,Guid DeviceId,string SpkiSha256,string Name,string Endpoint,string State,
    PeerGrants GrantsAtoB,PeerGrants GrantsBtoA,bool ConfirmedA,bool ConfirmedB,DateTimeOffset ExpiresUtc,string Transcript);
public sealed class PairInvitation {
    internal sealed record Wire(int v,string endpoint,Guid deviceId,string spkiSha256,Guid windowId,string nonceA,string secret,DateTimeOffset expiresUtc);
    internal readonly Wire Value;
    internal PairInvitation(Wire value){Value=value;}
    public string Endpoint=>Value.endpoint;
    public string SpkiSha256=>Value.spkiSha256;
    public Guid DeviceId=>Value.deviceId;
    public DateTimeOffset ExpiresUtc=>Value.expiresUtc;
    public string Encode(){var bytes=JsonSerializer.SerializeToUtf8Bytes(Value);return "mhpair1:"+Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_');}
    public override string ToString()=>"[redacted pairing invitation]";
    public static PairInvitation Decode(string text,DateTimeOffset now){
        if(text==null||text.Length>4096||!text.StartsWith("mhpair1:",StringComparison.Ordinal))throw new SyncProtocolException("invalid-invitation");string body=text[8..];if(body.Any(c=>!(char.IsAsciiLetterOrDigit(c)||c is '-' or '_')))throw new SyncProtocolException("invalid-invitation");
        byte[] bytes;try{var padded=body.Replace('-','+').Replace('_','/');bytes=Convert.FromBase64String(padded+new string('=',(4-padded.Length%4)%4));}catch(FormatException){throw new SyncProtocolException("invalid-invitation");}
        try{using var json=JsonDocument.Parse(bytes,new JsonDocumentOptions{MaxDepth=8});SyncWire.Canonical(json.RootElement);var wire=json.RootElement.Deserialize<Wire>(new JsonSerializerOptions{UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow})??throw new SyncProtocolException("invalid-invitation");
            if(wire.v!=1||wire.deviceId==Guid.Empty||wire.windowId==Guid.Empty||!PeerCertificates.IsPin(wire.spkiSha256)||!Nonce(wire.nonceA)||!Secret(wire.secret)||wire.expiresUtc.Offset!=TimeSpan.Zero||wire.expiresUtc<=now||wire.expiresUtc>now.AddSeconds(125))throw new SyncProtocolException("expired-or-invalid-invitation");ValidateEndpoint(wire.endpoint);return new(wire);
        }catch(JsonException){throw new SyncProtocolException("invalid-invitation");}
    }
    internal static bool Nonce(string? value)=>value is {Length:32}&&value.All(char.IsAsciiHexDigit);
    internal static bool Secret(string? value)=>value is {Length:64}&&value.All(char.IsAsciiHexDigit);
    internal static void ValidateEndpoint(string endpoint){if(endpoint==null||endpoint.Length>512||!Uri.TryCreate(endpoint,UriKind.Absolute,out var uri)||uri.Scheme!="https"||uri.Port is <1 or >65535||uri.UserInfo.Length!=0||uri.Query.Length!=0||uri.Fragment.Length!=0||uri.AbsolutePath!="/"||uri.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6))throw new SyncProtocolException("invalid-peer-endpoint");}
}

public sealed partial class PeerPairing : IAsyncDisposable {
    readonly IPeerIdentity identity;readonly PeerTrustStore trust;readonly string name;readonly Func<DateTimeOffset> clock;readonly SemaphoreSlim gate=new(1,1);
    readonly string dataEndpoint;
    PairInvitation.Wire? invitation;byte[]? secret;int failures;Guid? claimDevice;
    public PeerPairing(IPeerIdentity identity,PeerTrustStore trust,string name,string dataEndpoint,Func<DateTimeOffset>? clock=null){this.identity=identity;this.trust=trust;this.name=name;this.dataEndpoint=dataEndpoint;this.clock=clock??(()=>DateTimeOffset.UtcNow);PairInvitation.ValidateEndpoint(dataEndpoint);if(name.Length is <1 or >120||name.Any(char.IsControl))throw new ArgumentException("Invalid device name");}
    public async Task<PairInvitation> OpenAsync(string pairingEndpoint,CancellationToken ct=default){
        PairInvitation.ValidateEndpoint(pairingEndpoint);await gate.WaitAsync(ct);try{CloseWindow();secret=RandomNumberGenerator.GetBytes(32);invitation=new(1,pairingEndpoint,identity.DeviceId,identity.SpkiSha256,Guid.NewGuid(),Convert.ToHexString(RandomNumberGenerator.GetBytes(16)),Convert.ToHexString(secret),clock().AddSeconds(120));return new(invitation);}finally{gate.Release();}
    }
    internal async Task<bool> AcceptCertificateAsync(string pin,CancellationToken ct=default){
        await gate.WaitAsync(ct);try{
            if(invitation!=null&&secret!=null&&clock()<invitation.expiresUtc)return true;
            if(secret!=null)CloseWindow();
            // Outside an explicit invitation window only the key already bound
            // to a recoverable claim may ask for its status/final response.
            return (await trust.ListAsync(ct)).Any(p=>p.SpkiSha256==pin&&p.Audit!=null&&(p.State=="trusted"||p.State=="pending-finalization"&&clock()<p.ExpiresUtc));
        }finally{gate.Release();}
    }
    static string Transcript(Guid windowId,Guid claimId,Guid a,string pinA,Guid b,string pinB,string nonceA,string nonceB,DateTimeOffset expires,PeerGrants toB,PeerGrants toA)=>SyncWire.Hash(Encoding.UTF8.GetBytes(SyncWire.Json(new{protocol="mhpair1",windowId,claimId,deviceIdA=a,spkiA=pinA,deviceIdB=b,spkiB=pinB,nonceA,nonceB,expiresUtc=expires,grantsAtoB=toB,grantsBtoA=toA})));
    PairStatus Public(PeerTrust peer)=>new(peer.ClaimId,identity.DeviceId,identity.SpkiSha256,name,dataEndpoint,peer.State,peer.GrantedToPeer.Copy(),peer.GrantedByPeer.Copy(),peer.LocalConfirmed,peer.RemoteConfirmed,peer.ExpiresUtc,peer.Transcript);
    public async Task<PairStatus> ClaimAsync(string tlsClientPin,PairClaim claim,CancellationToken ct=default){
        if(!PeerCertificates.IsPin(tlsClientPin)||claim.DeviceId==Guid.Empty||claim.DeviceId==identity.DeviceId||claim.Name.Length is <1 or >120||claim.Name.Any(char.IsControl)||!PairInvitation.Nonce(claim.NonceB))throw new SyncProtocolException("invalid-pair-claim");claim.OfferedGrants.Validate();PairInvitation.ValidateEndpoint(claim.Endpoint);
        await gate.WaitAsync(ct);try{
            if(invitation==null||secret==null||clock()>=invitation.expiresUtc){CloseWindow();throw new SyncProtocolException("pair-window-expired");}
            bool matches=claim.WindowId==invitation.windowId&&claim.NonceA==invitation.nonceA&&PairInvitation.Secret(claim.Secret)&&CryptographicOperations.FixedTimeEquals(Convert.FromHexString(claim.Secret),secret);
            if(!matches){if(++failures>=5)CloseWindow();throw new SyncProtocolException("invalid-pair-secret");}
            if(claimDevice!=null){var existing=(await trust.ListAsync(ct)).SingleOrDefault(p=>p.DeviceId==claimDevice&&p.SpkiSha256==tlsClientPin&&p.State=="pending-finalization");if(existing!=null&&claim.DeviceId==claimDevice&&existing.Audit?.NonceB==claim.NonceB&&existing.Name==claim.Name&&existing.Endpoint==claim.Endpoint&&SyncWire.Json(existing.GrantedByPeer)==SyncWire.Json(claim.OfferedGrants))return Public(existing);throw new SyncProtocolException("pair-window-reserved");}
            var claimId=Guid.NewGuid();var expires=clock().AddSeconds(120);string transcript=Transcript(invitation.windowId,claimId,identity.DeviceId,identity.SpkiSha256,claim.DeviceId,tlsClientPin,claim.NonceA,claim.NonceB,expires,PeerGrants.None,claim.OfferedGrants);
            var peer=await trust.Update(claim.DeviceId,old=>old is {State:"trusted"}?throw new SyncProtocolException("peer-already-trusted"):new(claim.DeviceId,tlsClientPin,claim.Name,claim.Endpoint,claimId,"pending-finalization",PeerGrants.None,claim.OfferedGrants,false,false,expires,transcript,0,new(invitation.windowId,claim.NonceA,claim.NonceB,invitation.endpoint)),ct);claimDevice=claim.DeviceId;return Public(peer);
        }finally{gate.Release();}
    }
    async Task<PeerTrust> Pending(string pin,Guid claim,CancellationToken ct){var peer=(await trust.ListAsync(ct)).SingleOrDefault(p=>p.SpkiSha256==pin&&p.ClaimId==claim)??throw new SyncProtocolException("unknown-pair-claim");if(peer.State=="revoked")throw new SyncProtocolException("peer-revoked");if(peer.State!="trusted"&&clock()>=peer.ExpiresUtc)throw new SyncProtocolException("pair-claim-expired");return peer;}
    public async Task<PairStatus> StatusAsync(string tlsClientPin,Guid claimId,CancellationToken ct=default)=>Public(await Pending(tlsClientPin,claimId,ct));
    // Called only by the local UI's explicit directed-grant confirmation.
    public async Task<PairStatus> ConfirmLocalAsync(Guid peerId,PeerGrants grants,CancellationToken ct=default){
        grants.Validate();await gate.WaitAsync(ct);try{var old=(await trust.ListAsync(ct)).SingleOrDefault(p=>p.DeviceId==peerId)??throw new SyncProtocolException("unknown-pair-claim");await Pending(old.SpkiSha256,old.ClaimId,ct);if(old.LocalConfirmed){if(SyncWire.Json(old.GrantedToPeer)!=SyncWire.Json(grants))throw new SyncProtocolException("pair-grants-already-confirmed");return Public(old);}
            var next=await trust.Update(peerId,p=>{var current=p!;var audit=current.Audit??throw new SyncProtocolException("missing-pair-audit");return current with{GrantedToPeer=grants,LocalConfirmed=true,State=current.RemoteConfirmed?"trusted":"pending-finalization",Transcript=Transcript(audit.WindowId,current.ClaimId,identity.DeviceId,identity.SpkiSha256,current.DeviceId,current.SpkiSha256,audit.NonceA,audit.NonceB,current.ExpiresUtc,grants,current.GrantedByPeer)};},ct);return Public(next);
        }finally{gate.Release();}
    }
    // The pinned TLS client confirms precisely the final grants shown to it.
    public async Task<PairStatus> ConfirmRemoteAsync(string tlsClientPin,Guid claimId,PeerGrants acceptedAtoB,PeerGrants offeredBtoA,CancellationToken ct=default){
        acceptedAtoB.Validate();offeredBtoA.Validate();await gate.WaitAsync(ct);try{var peer=await Pending(tlsClientPin,claimId,ct);if(!peer.LocalConfirmed)throw new SyncProtocolException("awaiting-local-confirmation");if(SyncWire.Json(peer.GrantedToPeer)!=SyncWire.Json(acceptedAtoB)||SyncWire.Json(peer.GrantedByPeer)!=SyncWire.Json(offeredBtoA))throw new SyncProtocolException("pair-grants-mismatch");
            if(peer.RemoteConfirmed&&peer.State=="trusted")return Public(peer);var next=await trust.Update(peer.DeviceId,p=>p! with{RemoteConfirmed=true,State="trusted"},ct);CloseWindow();return Public(next);
        }finally{gate.Release();}
    }
    public async Task CancelAsync(CancellationToken ct=default){await gate.WaitAsync(ct);try{if(claimDevice is Guid id)await trust.RevokeAsync(id,ct);CloseWindow();}finally{gate.Release();}}
    void CloseWindow(){if(secret!=null)CryptographicOperations.ZeroMemory(secret);secret=null;invitation=null;failures=0;claimDevice=null;}
    public async ValueTask DisposeAsync(){await gate.WaitAsync();try{CloseWindow();}finally{gate.Release();}}
}
