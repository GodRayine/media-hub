using System.Net;
using System.Net.NetworkInformation;
using System.Security.Cryptography;
using System.Text.Json;
namespace MediaHub.Infrastructure;

public sealed record PeerNetworkState(Guid Device,string Name,string Endpoint,string PairingEndpoint,bool Persistent,string? StorageNotice);
public sealed record PeerExchangeState(Guid Peer,DateTimeOffset? LastSuccess,string Status);

// Host composition owns the listeners, trust leases, pairing window, and sync
// loop together. Extensions receive a scoped port rather than this instance.
public sealed partial class PeerNode : IAsyncDisposable {
    sealed record Ports(int Data,int Pair);
    readonly SqliteProfile profile;
    readonly IPeerIdentity identity;
    readonly PeerDataApi data;
    readonly PeerHttpServer dataServer,pairServer;
    readonly PeerSyncWorker sync;
    readonly PeerHttpClient client;
    readonly string name;
    readonly PeerHostServices? services;
    readonly CancellationTokenSource lifetime=new();
    int disposed;
    PeerDiscovery? discovery;
    public string? DiscoveryNotice {get;private set;}
    public NearbyPeer[] Nearby=>discovery?.Nearby??[];
    internal object? DiscoveryDiagnostics=>discovery?.Diagnostics;
    public PeerTrustStore Trust {get;}
    public PeerPairing Pairing {get;}
    public PeerNetworkState State {get;}
    public event Action? Changed;
    PeerNode(SqliteProfile profile,IPeerIdentity identity,string name,IPAddress address,Ports ports,bool allowLoopback,PeerHostServices? services){
        this.profile=profile;this.identity=identity;this.name=name;this.services=services;Trust=new(profile,identity);data=new(profile,identity,Trust,services);
        IPeerTlsListener? dataListener=null,pairListener=null;PeerHttpServer? startedData=null,startedPair=null;
        try{
            dataListener=identity.Transport.Listen(address,ports.Data,pin=>Trust.IsTrustedAsync(pin).GetAwaiter().GetResult());
            string endpoint=Endpoint(address,dataListener.Port);
            Pairing=new(identity,Trust,name,endpoint);
            pairListener=identity.Transport.Listen(address,ports.Pair,pin=>Pairing.AcceptCertificateAsync(pin).GetAwaiter().GetResult());
            State=new(identity.DeviceId,name,endpoint,Endpoint(address,pairListener.Port),identity.Persistent,identity.StorageNotice);
            client=new(identity.Transport,allowLoopback);
            dataServer=startedData=new(dataListener,data.HandleAsync,8);dataListener=null;
            pairServer=startedPair=new(pairListener,async(r,c)=>{var result=await Pairing.HandleAsync(r,c);Notify();return result;});pairListener=null;
            sync=new(profile,Trust,client,Notify);
        }catch{if(startedPair!=null)startedPair.DisposeAsync().AsTask().GetAwaiter().GetResult();if(startedData!=null)startedData.DisposeAsync().AsTask().GetAwaiter().GetResult();if(dataListener!=null)dataListener.DisposeAsync().AsTask().GetAwaiter().GetResult();if(pairListener!=null)pairListener.DisposeAsync().AsTask().GetAwaiter().GetResult();Trust.DisposeAsync().AsTask().GetAwaiter().GetResult();throw;}
    }
    static string Endpoint(IPAddress address,int port)=>new UriBuilder("https",address.ToString(),port).Uri.GetLeftPart(UriPartial.Authority);
    public static IPAddress? LanAddress()=>NetworkInterface.GetAllNetworkInterfaces()
        .Where(n=>n.OperationalStatus==OperationalStatus.Up&&n.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.Wireless80211)
        .OrderByDescending(n=>n.GetIPProperties().GatewayAddresses.Count>0)
        .SelectMany(n=>n.GetIPProperties().UnicastAddresses).Select(a=>a.Address)
        .FirstOrDefault(ip=>ip.AddressFamily==System.Net.Sockets.AddressFamily.InterNetwork&&PeerHttpClient.Lan(ip));
    public static Task<PeerNode> OpenAsync(SqliteProfile profile,IPeerIdentity identity,string name,IPAddress address,PeerHostServices? services=null,CancellationToken ct=default,bool automatic=true)=>OpenCore(profile,identity,name,address,false,services,automatic,ct);
    internal static Task<PeerNode> OpenForQualificationAsync(SqliteProfile profile,IPeerIdentity identity,string name,IPAddress address,PeerHostServices? services=null,bool automatic=true,CancellationToken ct=default)=>OpenCore(profile,identity,name,address,true,services,automatic,ct);
    static async Task<PeerNode> OpenCore(SqliteProfile profile,IPeerIdentity identity,string name,IPAddress address,bool allowLoopback,PeerHostServices? services,bool automatic,CancellationToken ct){
        if(!PeerHttpClient.Lan(address)&&!(allowLoopback&&IPAddress.IsLoopback(address)))throw new SyncProtocolException("peer-outside-lan");
        if(name.Length is <1 or >120||name.Any(char.IsControl))throw new ArgumentException("Invalid device name");
        await profile.ConfigureSyncAsync(identity.DeviceId,ct:ct);
        Ports ports=new(0,0);var json=await profile.ReadAsync("host","peer-ports",ct);
        if(json!=null)try{var saved=JsonSerializer.Deserialize<Ports>(json);if(saved is {Data:>0 and <=65535,Pair:>0 and <=65535}&&saved.Data!=saved.Pair)ports=saved;}catch(JsonException){}
        var node=new PeerNode(profile,identity,name,address,ports,allowLoopback,services);
        try{
            await profile.WriteAsync("host","peer-ports",JsonSerializer.Serialize(new Ports(node.dataServer.Port,node.pairServer.Port)),ct);
            if(!allowLoopback)try{node.discovery=new(address,name,node.State.Endpoint,node.Notify);}catch(Exception e)when(e is System.Net.Sockets.SocketException or UnauthorizedAccessException){node.DiscoveryNotice="Автопоиск в сети недоступен. Используйте приглашение с другого устройства.";}
            if(automatic)node.sync.Start();return node;
        }
        catch{await node.DisposeAsync();throw;}
    }
    void Notify()=>Changed?.Invoke();
    public Task<PeerTrust[]> ReadAsync(CancellationToken ct=default)=>Trust.ListAsync(ct);
    public PeerExchangeState[] ExchangeStates=>sync.States;
    public Task<PairInvitation> InviteAsync(CancellationToken ct=default)=>Pairing.OpenAsync(State.PairingEndpoint,ct);
    public async Task<PeerTrust> ClaimAsync(string encoded,PeerGrants offered,CancellationToken ct=default){
        offered.Validate();var invitation=PairInvitation.Decode(encoded,DateTimeOffset.UtcNow);
        if(invitation.DeviceId==identity.DeviceId)throw new SyncProtocolException("self-pairing");
        var claim=new PairClaim(invitation.Value.windowId,invitation.Value.nonceA,Convert.ToHexString(RandomNumberGenerator.GetBytes(16)),invitation.Value.secret,identity.DeviceId,name,State.Endpoint,offered);
        var status=await Request<PairStatus>(invitation.Endpoint,invitation.SpkiSha256,"POST","/pair/v1/claim",claim,ct);
        var result=await Pairing.StoreClientClaimAsync(invitation,claim,status,invitation.SpkiSha256,ct);Notify();return result;
    }
    public async Task<PeerTrust> RefreshClaimAsync(Guid id,CancellationToken ct=default){
        var peer=(await Trust.ListAsync(ct)).SingleOrDefault(p=>p.DeviceId==id)??throw new SyncProtocolException("peer-not-found");
        if(peer.Audit is not {Client:true} audit||peer.State!="pending-finalization")return peer;
        var status=await Request<PairStatus>(audit.PairingEndpoint,peer.SpkiSha256,"GET","/pair/v1/status?claim="+peer.ClaimId.ToString("N"),null,ct);
        // A poll never confirms new rights. Previously persisted local intent
        // may finish the same claim after a lost final response.
        peer=await Pairing.RefreshClientStatusAsync(status,peer.SpkiSha256,ct);
        if(peer.LocalConfirmed){
            status=await Request<PairStatus>(audit.PairingEndpoint,peer.SpkiSha256,"POST","/pair/v1/confirm",new{ClaimId=peer.ClaimId,AcceptedAtoB=peer.GrantedByPeer,OfferedBtoA=peer.GrantedToPeer},ct);
            peer=await Pairing.ApplyClientFinalAsync(status,peer.SpkiSha256,ct);sync.Wake();
        }
        Notify();return peer;
    }
    public async Task<PeerTrust> ConfirmAsync(Guid id,PeerGrants offered,PeerGrants accepted,CancellationToken ct=default){
        var peer=(await Trust.ListAsync(ct)).SingleOrDefault(p=>p.DeviceId==id)??throw new SyncProtocolException("peer-not-found");
        if(peer.Audit is {Client:true} audit){
            var status=await Request<PairStatus>(audit.PairingEndpoint,peer.SpkiSha256,"GET","/pair/v1/status?claim="+peer.ClaimId.ToString("N"),null,ct);
            await Pairing.ConfirmClientLocalAsync(status,peer.SpkiSha256,offered,accepted,ct);
            status=await Request<PairStatus>(audit.PairingEndpoint,peer.SpkiSha256,"POST","/pair/v1/confirm",new{ClaimId=peer.ClaimId,AcceptedAtoB=accepted,OfferedBtoA=offered},ct);
            peer=await Pairing.ApplyClientFinalAsync(status,peer.SpkiSha256,ct);
        }else{
            if(SyncWire.Json(accepted)!=SyncWire.Json(peer.GrantedByPeer))throw new SyncProtocolException("pair-grants-mismatch");
            await Pairing.ConfirmLocalAsync(id,offered,ct);peer=(await Trust.ListAsync(ct)).Single(p=>p.DeviceId==id);
        }
        Notify();sync.Wake();return peer;
    }
    public async Task RevokeAsync(Guid id,CancellationToken ct=default){await Trust.RevokeAsync(id,ct);sync.Wake();Notify();}
    public async Task SetGrantsAsync(Guid id,PeerGrants grants,CancellationToken ct=default){await Trust.SetGrantsAsync(id,grants,ct);sync.Wake();Notify();}
    public async Task SetEndpointAsync(Guid id,string endpoint,CancellationToken ct=default){
        var peer=(await Trust.ListAsync(ct)).SingleOrDefault(p=>p.DeviceId==id&&p.State=="trusted")??throw new SyncProtocolException("peer-not-trusted");
        var info=await Request<JsonElement>(endpoint,peer.SpkiSha256,"GET","/peer/v1/info",null,ct);
        if(info.GetProperty("deviceId").GetGuid()!=id)throw new SyncProtocolException("peer-identity-mismatch");
        await Trust.Update(id,p=>p! with{Endpoint=endpoint},ct);sync.Wake();Notify();
    }
    internal async Task<T> Request<T>(string endpoint,string pin,string method,string target,object? body,CancellationToken ct){
        var response=await client.SendAsync(endpoint,pin,method,target,body,ct);
        if(response.Status!=200){var error=PeerHttp.Json<JsonElement>(response.Body);throw new SyncProtocolException(error.GetProperty("code").GetString()??"peer-request-failed");}return PeerHttp.Json<T>(response.Body);
    }
    public Task ExchangeAsync(Guid id,CancellationToken ct=default)=>sync.ExchangeAsync(id,ct);
    public void SetAutomatic(bool active){sync.Automatic=active;sync.Start();if(active)sync.Wake();}
    public Task<PeerRoot[]> OwnRootsAsync(CancellationToken ct=default)=>data.OwnRootsAsync(ct);
    async Task<PeerTrust> Trusted(Guid id,CancellationToken ct)=>(await Trust.ListAsync(ct)).SingleOrDefault(p=>p.DeviceId==id&&p.State=="trusted")??throw new SyncProtocolException("peer-not-trusted");
    public async Task<PeerRoot[]> RemoteRootsAsync(Guid id,CancellationToken ct=default){var peer=await Trusted(id,ct);using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct,(await Trust.AuthorizeAsync(peer.SpkiSha256,_=>true,ct)).Revoked);return await Request<PeerRoot[]>(peer.Endpoint,peer.SpkiSha256,"GET","/peer/v1/roots",null,stop.Token);}
    public async Task<PeerFilePage> RemoteFilesAsync(Guid id,string root,string? cursor=null,CancellationToken ct=default){
        if(!Guid.TryParseExact(root,"N",out var rootId)||rootId==Guid.Empty||cursor!=null&&!PeerCursorCodec.IsToken(cursor))throw new SyncProtocolException("invalid-query");var peer=await Trusted(id,ct);
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct,(await Trust.AuthorizeAsync(peer.SpkiSha256,_=>true,ct)).Revoked);
        return await Request<PeerFilePage>(peer.Endpoint,peer.SpkiSha256,"GET","/peer/v1/library?root="+root+(cursor==null?"":"&cursor="+cursor),null,stop.Token);
    }
    public async Task<PeerRemoteAssetStream> OpenAssetAsync(Guid id,PeerFile file,CancellationToken ct=default){
        var peer=await Trusted(id,ct);var lease=await Trust.AuthorizeAsync(peer.SpkiSha256,_=>true,ct);
        // The stream owns its linked lifetime. Local revoke cancels it even if
        // the remote host has not received a grant update yet.
        var stream=new PeerRemoteAssetStream(client,peer.Endpoint,peer.SpkiSha256,file,lease.Revoked,lifetime.Token,ct);
        try{await stream.InitializeAsync(ct);return stream;}catch{await stream.DisposeAsync();throw;}
    }
    public async ValueTask DisposeAsync(){
        if(Interlocked.Exchange(ref disposed,1)!=0)return;lifetime.Cancel();
        try{if(discovery!=null)await discovery.DisposeAsync();await sync.DisposeAsync();await Trust.DisposeAsync();await pairServer.DisposeAsync();await dataServer.DisposeAsync();await Pairing.DisposeAsync();await data.DisposeAsync();await copies.WaitAsync();await copies.WaitAsync();copies.Release(2);}
        finally{identity.Dispose();lifetime.Dispose();}
    }
}
