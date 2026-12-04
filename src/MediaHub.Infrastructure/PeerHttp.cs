using System.Globalization;
using System.Net;
using System.Security.Authentication;
using System.Text;
using System.Text.Json;
namespace MediaHub.Infrastructure;

public sealed record PeerHttpRequest(string Method,string Target,byte[] Body,string RemoteSpki){public IReadOnlyDictionary<string,string> Headers {get;init;}=new Dictionary<string,string>();}
public sealed record PeerHttpResponse(int Status,byte[] Body,CancellationToken Revoked=default){
    public static PeerHttpResponse Json<T>(int status,T value)=>new(status,JsonSerializer.SerializeToUtf8Bytes(value));
    internal PeerAssetBody? File {get;init;}
}
internal sealed record PeerAssetBody(Stream Content,long Offset,long Length,long Total,string Hash,string Root) : IAsyncDisposable {public ValueTask DisposeAsync()=>Content.DisposeAsync();}
internal static class PeerHttp {
    internal sealed record Message(string Start,Dictionary<string,string> Headers,byte[] Body);
    internal sealed record Head(string Start,Dictionary<string,string> Headers,long Length,byte[] Prefix);
    internal static async Task<Head> ReadHead(Stream stream,long maximum,CancellationToken ct){
        using var buffer=new MemoryStream();var chunk=new byte[2048];int end=-1;
        while(end<0){int n=await stream.ReadAsync(chunk,ct);if(n==0)throw new IOException("Truncated peer headers");buffer.Write(chunk,0,n);var bytes=buffer.GetBuffer();for(int i=Math.Max(0,(int)buffer.Length-n-3);i+3<buffer.Length;i++)if(bytes[i]==13&&bytes[i+1]==10&&bytes[i+2]==13&&bytes[i+3]==10){end=i+4;break;}if(end<0&&buffer.Length>16384||end>16384)throw new SyncProtocolException("header-quota");}
        var all=buffer.GetBuffer();if(all.AsSpan(0,end).ContainsAnyInRange((byte)128,byte.MaxValue))throw new SyncProtocolException("invalid-http-header");string[] lines=Encoding.ASCII.GetString(all,0,end-4).Split("\r\n",StringSplitOptions.None);if(lines.Length is <1 or >65||lines[0].Length>2048)throw new SyncProtocolException("invalid-http-header");
        var headers=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);foreach(var line in lines.Skip(1)){int colon=line.IndexOf(':');if(colon<1||line[..colon].Any(c=>!(char.IsAsciiLetterOrDigit(c)||c=='-'))||line[(colon+1)..].Any(c=>char.IsControl(c)&&c!='\t')||!headers.TryAdd(line[..colon],line[(colon+1)..].Trim()))throw new SyncProtocolException("invalid-http-header");}
        if(headers.ContainsKey("Transfer-Encoding")||headers.ContainsKey("Expect")||!headers.TryGetValue("Content-Length",out var length)||!long.TryParse(length,NumberStyles.None,CultureInfo.InvariantCulture,out long size)||size<0||size>maximum||length!=size.ToString(CultureInfo.InvariantCulture))throw new SyncProtocolException("invalid-body-length");
        int have=checked((int)buffer.Length-end);if(have>size)throw new SyncProtocolException("http-pipelining-disabled");return new(lines[0],headers,size,all.AsSpan(end,have).ToArray());
    }
    internal static async Task<Message> Read(Stream stream,CancellationToken ct){
        var head=await ReadHead(stream,SyncWire.MaxPage,ct);var body=new byte[checked((int)head.Length)];head.Prefix.CopyTo(body,0);int have=head.Prefix.Length;
        while(have<body.Length){int n=await stream.ReadAsync(body.AsMemory(have),ct);if(n==0)throw new IOException("Truncated peer body");have+=n;}return new(head.Start,head.Headers,body);
    }
    internal static async Task Write(Stream stream,string first,string host,byte[] body,CancellationToken ct){if(body.Length>SyncWire.MaxPage)throw new SyncProtocolException("page-quota");string header=first+"\r\n"+(host.Length==0?"":"Host: "+host+"\r\n")+"Content-Type: application/json\r\nContent-Length: "+body.Length.ToString(CultureInfo.InvariantCulture)+"\r\nConnection: close\r\n\r\n";await stream.WriteAsync(Encoding.ASCII.GetBytes(header),ct);await stream.WriteAsync(body,ct);await stream.FlushAsync(ct);}
    internal static async Task WriteAsset(Stream stream,int status,PeerAssetBody file,CancellationToken ct){
        string header="HTTP/1.1 "+status+" Result\r\nContent-Type: application/octet-stream\r\nContent-Length: "+file.Length.ToString(CultureInfo.InvariantCulture)+"\r\nAccept-Ranges: bytes\r\nETag: \""+file.Hash+"\"\r\nX-Asset-Bytes: "+file.Total.ToString(CultureInfo.InvariantCulture)+"\r\n"+(status==206?"Content-Range: bytes "+file.Offset.ToString(CultureInfo.InvariantCulture)+"-"+(file.Offset+file.Length-1).ToString(CultureInfo.InvariantCulture)+"/"+file.Total.ToString(CultureInfo.InvariantCulture)+"\r\n":"")+"Connection: close\r\n\r\n";
        await stream.WriteAsync(Encoding.ASCII.GetBytes(header),ct);file.Content.Position=file.Offset;
        byte[] chunk=new byte[1024*1024];long remaining=file.Length;
        while(remaining>0){using var idle=CancellationTokenSource.CreateLinkedTokenSource(ct);idle.CancelAfter(TimeSpan.FromSeconds(30));int n=await file.Content.ReadAsync(chunk.AsMemory(0,(int)Math.Min(chunk.Length,remaining)),idle.Token);if(n==0)throw new IOException("Truncated peer asset");await stream.WriteAsync(chunk.AsMemory(0,n),idle.Token);remaining-=n;}
        await stream.FlushAsync(ct);
    }
    internal static T Json<T>(byte[] body){using var json=JsonDocument.Parse(body,new JsonDocumentOptions{MaxDepth=32});SyncWire.Canonical(json.RootElement);return json.RootElement.Deserialize<T>(new JsonSerializerOptions{UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow})??throw new SyncProtocolException("invalid-json");}
    internal static int Status(string code)=>code switch{"unauthenticated"=>401,"grant-denied"=>403,"not-found"=>404,"range-not-satisfiable"=>416,"quota-exceeded" or "page-quota"=>413,"snapshot-quota"=>429,"unsupported-api"=>426,_=>409};
}

public sealed class PeerHttpServer : IAsyncDisposable {
    readonly IPeerTlsListener listener;readonly CancellationTokenSource lifetime=new();readonly Task[] workers;readonly Func<PeerHttpRequest,CancellationToken,Task<PeerHttpResponse>> handler;
    public int Port=>listener.Port;
    public PeerHttpServer(IPeerTlsListener listener,Func<PeerHttpRequest,CancellationToken,Task<PeerHttpResponse>> handler,int concurrency=4){if(concurrency is <1 or >8)throw new ArgumentOutOfRangeException(nameof(concurrency));this.listener=listener;this.handler=handler;workers=Enumerable.Range(0,concurrency).Select(_=>Task.Run(Serve)).ToArray();}
    async Task Serve(){
        while(!lifetime.IsCancellationRequested){
            try{await using var connection=await listener.AcceptAsync(lifetime.Token);using var deadline=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);deadline.CancelAfter(TimeSpan.FromSeconds(30));
                PeerHttpResponse response;try{var message=await PeerHttp.Read(connection.Stream,deadline.Token);var first=message.Start.Split(' ');if(first.Length!=3||first[2]!="HTTP/1.1"||first[0] is not ("GET" or "POST")||!first[1].StartsWith('/')||first[1].StartsWith("//")||first[1].Any(c=>char.IsControl(c)||c=='#')||!message.Headers.ContainsKey("Host"))throw new SyncProtocolException("invalid-http-request");response=await handler(new(first[0],first[1],message.Body,connection.RemoteSpki){Headers=message.Headers},deadline.Token);}
                catch(SyncProtocolException e){response=PeerHttpResponse.Json(PeerHttp.Status(e.Code),new{code=e.Code});}catch(JsonException){response=PeerHttpResponse.Json(400,new{code="invalid-json"});}catch(Exception e)when(e is not OperationCanceledException and not OutOfMemoryException){response=PeerHttpResponse.Json(400,new{code="invalid-request"});}
                await using var file=response.File;
                // Asset lifetime is controlled by an idle timeout per chunk,
                // not the 30s JSON request deadline (a film can be much larger).
                if(file!=null)deadline.CancelAfter(Timeout.InfiniteTimeSpan);
                using var responseStop=CancellationTokenSource.CreateLinkedTokenSource(deadline.Token,response.Revoked);using var revoked=response.Revoked.Register(connection.Abort);
                if(file!=null)await PeerHttp.WriteAsset(connection.Stream,response.Status,file,responseStop.Token);
                else await PeerHttp.Write(connection.Stream,"HTTP/1.1 "+response.Status+" Result","",response.Body,responseStop.Token);
            }catch(OperationCanceledException)when(lifetime.IsCancellationRequested){break;}
            catch(Exception e)when(e is IOException or AuthenticationException or OperationCanceledException or System.Net.Sockets.SocketException or ObjectDisposedException){if(!lifetime.IsCancellationRequested)await Task.Delay(50,lifetime.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);}
        }
    }
    public async ValueTask DisposeAsync(){lifetime.Cancel();await listener.DisposeAsync();try{await Task.WhenAll(workers);}finally{lifetime.Dispose();}}
}

public sealed partial class PeerHttpClient {
    readonly IPeerTlsTransport transport;readonly bool allowLoopback;
    public PeerHttpClient(IPeerTlsTransport transport):this(transport,false){}
    internal PeerHttpClient(IPeerTlsTransport transport,bool allowLoopback){this.transport=transport;this.allowLoopback=allowLoopback;}
    internal static bool Lan(IPAddress ip){if(ip.IsIPv4MappedToIPv6)ip=ip.MapToIPv4();var b=ip.GetAddressBytes();return b.Length==4?(b[0]==10||b[0]==172&&b[1] is >=16 and <=31||b[0]==192&&b[1]==168||b[0]==169&&b[1]==254):(ip.IsIPv6LinkLocal||(b[0]&0xfe)==0xfc);}
    public async Task<PeerHttpResponse> SendAsync(string endpoint,string pin,string method,string target,object? body,CancellationToken ct=default){
        PairInvitation.ValidateEndpoint(endpoint);if(method is not ("GET" or "POST")||target.Length is <1 or >2048||!target.StartsWith('/')||target.StartsWith("//")||target.Any(c=>c<'!'||c>'~'||c=='#'))throw new SyncProtocolException("invalid-http-request");var uri=new Uri(endpoint);using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);deadline.CancelAfter(TimeSpan.FromSeconds(30));
        var addresses=await Dns.GetHostAddressesAsync(uri.DnsSafeHost,deadline.Token);var address=addresses.FirstOrDefault(ip=>Lan(ip)||allowLoopback&&IPAddress.IsLoopback(ip))??throw new SyncProtocolException("peer-outside-lan");
        await using var connection=await transport.ConnectAsync(address.ToString(),uri.Port,pin,deadline.Token);await PeerHttp.Write(connection.Stream,method+" "+target+" HTTP/1.1",uri.Authority,body==null?[]:JsonSerializer.SerializeToUtf8Bytes(body),deadline.Token);var response=await PeerHttp.Read(connection.Stream,deadline.Token);var first=response.Start.Split(' ');if(first.Length<2||first[0]!="HTTP/1.1"||!int.TryParse(first[1],out int status)||status is <100 or >599)throw new SyncProtocolException("invalid-http-response");return new(status,response.Body);
    }
}

public sealed partial class PeerPairing {
    sealed record RemoteConfirmation(Guid ClaimId,PeerGrants AcceptedAtoB,PeerGrants OfferedBtoA);
    public Task<PeerHttpResponse> HandleAsync(PeerHttpRequest request,CancellationToken ct){
        // This handler is installed ONLY on the separate pairing listener.
        if(request.Method=="POST"&&request.Target=="/pair/v1/claim")return ClaimResponse(request,ct);
        if(request.Method=="POST"&&request.Target=="/pair/v1/confirm")return ConfirmResponse(request,ct);
        if(request.Method=="GET"&&request.Target.StartsWith("/pair/v1/status?claim=",StringComparison.Ordinal)&&Guid.TryParseExact(request.Target[22..],"N",out var id))return StatusResponse(request.RemoteSpki,id,ct);
        return Task.FromResult(PeerHttpResponse.Json(404,new{code="not-found"}));
    }
    async Task<PeerHttpResponse> ClaimResponse(PeerHttpRequest r,CancellationToken ct)=>PeerHttpResponse.Json(200,await ClaimAsync(r.RemoteSpki,PeerHttp.Json<PairClaim>(r.Body),ct));
    async Task<PeerHttpResponse> ConfirmResponse(PeerHttpRequest r,CancellationToken ct){var value=PeerHttp.Json<RemoteConfirmation>(r.Body);return PeerHttpResponse.Json(200,await ConfirmRemoteAsync(r.RemoteSpki,value.ClaimId,value.AcceptedAtoB,value.OfferedBtoA,ct));}
    async Task<PeerHttpResponse> StatusResponse(string pin,Guid claim,CancellationToken ct)=>PeerHttpResponse.Json(200,await StatusAsync(pin,claim,ct));
}
