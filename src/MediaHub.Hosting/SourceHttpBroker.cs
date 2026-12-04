using System.Net;
using System.Net.Sockets;
using System.Text;
using MediaHub.Application.Contracts;

namespace MediaHub.Hosting;

public sealed record SourceHttpResponse(int Status,string Body,string ContentType,string Version,string Url);

// One broker and concurrency budget per active source, shared by every consumer.
// Actual socket address is selected from a checked DNS result; HttpClient never
// resolves it again and TLS still validates the original HTTPS hostname.
public sealed class SourceHttpBroker : IAsyncDisposable {
    readonly HashSet<string> domains;
    readonly HttpClient client;
    readonly SemaphoreSlim slots=new(4,4);
    readonly CancellationTokenSource lifetime;
    readonly Func<bool> active;
    public SourceHttpBroker(IEnumerable<string> domains,CancellationToken stopping,Func<bool> active){
        this.domains=domains.ToHashSet(StringComparer.Ordinal);this.active=active;lifetime=CancellationTokenSource.CreateLinkedTokenSource(stopping);
        client=new(new SocketsHttpHandler{AllowAutoRedirect=false,UseProxy=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.None,ConnectTimeout=TimeSpan.FromSeconds(15),MaxConnectionsPerServer=4,PooledConnectionLifetime=TimeSpan.Zero,ConnectCallback=Connect}){Timeout=Timeout.InfiniteTimeSpan};
    }
    Uri Check(string value){
        if(value==null||value.Length>8192||!Uri.TryCreate(value,UriKind.Absolute,out var uri)||uri.Scheme!="https"||uri.Port!=443||uri.UserInfo.Length!=0||uri.Fragment.Length!=0||uri.HostNameType!=UriHostNameType.Dns||!domains.Contains(uri.IdnHost.ToLowerInvariant()))throw new PackageException("source-domain","Источник запросил адрес вне разрешённых HTTPS доменов.");
        return uri;
    }
    async ValueTask<Stream> Connect(SocketsHttpConnectionContext context,CancellationToken ct){
        if(!active()||!domains.Contains(context.DnsEndPoint.Host.ToLowerInvariant())||context.DnsEndPoint.Port!=443)throw new PackageException("source-domain","Нет разрешения на это соединение.");
        var addresses=await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host,ct);if(addresses.Length==0||addresses.Any(a=>!PublicNetwork.IsPublic(a)))throw new PackageException("source-private-network","Источникам недоступны локальные, служебные и частные адреса.");
        Exception? last=null;
        foreach(var address in addresses){var socket=new Socket(address.AddressFamily,SocketType.Stream,ProtocolType.Tcp);try{await socket.ConnectAsync(new IPEndPoint(address,context.DnsEndPoint.Port),ct);return new NetworkStream(socket,true);}catch(Exception e){last=e;socket.Dispose();}}
        throw new HttpRequestException("Source public connection unavailable",last);
    }
    public async Task<SourceHttpResponse> GetAsync(string address,CancellationToken ct){
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct,lifetime.Token);limit.CancelAfter(TimeSpan.FromSeconds(30));ct=limit.Token;
        await slots.WaitAsync(ct);try{
            var uri=Check(address);
            for(int redirects=0;redirects<=5;redirects++){
                ct.ThrowIfCancellationRequested();if(!active())throw new PackageException("source-disabled","Источник отключён.");
                Check(uri.AbsoluteUri);using var request=new HttpRequestMessage(HttpMethod.Get,uri){Version=HttpVersion.Version11,VersionPolicy=HttpVersionPolicy.RequestVersionExact};request.Headers.UserAgent.ParseAdd("MediaHub/"+typeof(SourceHttpBroker).Assembly.GetName().Version);request.Headers.Accept.ParseAdd("application/json,text/plain;q=0.8");request.Headers.AcceptEncoding.ParseAdd("identity");
                using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
                if((int)response.StatusCode is 301 or 302 or 303 or 307 or 308){if(redirects==5||response.Headers.Location==null)throw new PackageException("source-redirect","Источник превысил предел перенаправлений.");uri=Check(new Uri(uri,response.Headers.Location).AbsoluteUri);continue;}
                if(response.Content.Headers.ContentLength>16*1024*1024||response.Content.Headers.ContentEncoding.Any(e=>!e.Equals("identity",StringComparison.OrdinalIgnoreCase)))throw new PackageException("source-body","Ответ слишком большой или использует неподдерживаемое сжатие.");
                using var body=await response.Content.ReadAsStreamAsync(ct);using var buffer=new MemoryStream();byte[] chunk=new byte[32768];int n;
                while((n=await body.ReadAsync(chunk,ct))>0){if(buffer.Length+n>16*1024*1024)throw new PackageException("source-body","Ответ источника больше16МиБ.");buffer.Write(chunk,0,n);}
                if(!active())throw new PackageException("source-disabled","Источник отключён.");
                var bytes=buffer.ToArray();string text=new UTF8Encoding(false,true).GetString(bytes);string? etag=response.Headers.ETag?.ToString();string version=etag is {Length:>0 and <=256}?etag:Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
                return new((int)response.StatusCode,text,response.Content.Headers.ContentType?.MediaType??"",version,uri.AbsoluteUri);
            }
            throw new PackageException("source-redirect","Не удалось завершить перенаправление.");
        }finally{slots.Release();}
    }
    public ValueTask DisposeAsync(){lifetime.Cancel();client.Dispose();lifetime.Dispose();return ValueTask.CompletedTask;}
}
