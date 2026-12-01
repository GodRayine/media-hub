using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
namespace MediaHub.Infrastructure.Downloads;

internal sealed class DownloadHttp : IDisposable {
    readonly HttpClient client;
    public DownloadHttp():this(new SocketsHttpHandler{AllowAutoRedirect=false,UseCookies=false,UseProxy=false,ConnectTimeout=TimeSpan.FromSeconds(15),ConnectCallback=Connect}){}
    internal DownloadHttp(HttpMessageHandler handler){client=new(handler){Timeout=Timeout.InfiniteTimeSpan};}
    internal static bool Public(IPAddress address){
        if(address.IsIPv4MappedToIPv6)address=address.MapToIPv4();var b=address.GetAddressBytes();
        if(IPAddress.IsLoopback(address)||address.Equals(IPAddress.Any)||address.Equals(IPAddress.IPv6Any)||address.IsIPv6LinkLocal||address.IsIPv6Multicast||address.IsIPv6SiteLocal)return false;
        return b.Length==4?!(b[0] is 0 or 10 or 127||b[0]>=224||b[0]==169&&b[1]==254||b[0]==172&&b[1] is >=16 and <=31||b[0]==192&&b[1]==168||b[0]==100&&b[1] is >=64 and <=127):!(b[0] is 0xfc or 0xfd);
    }
    static async ValueTask<Stream> Connect(SocketsHttpConnectionContext context,CancellationToken ct){
        var addresses=await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host,ct);
        if(addresses.Length==0||addresses.Any(a=>!Public(a)))throw new HttpRequestException("Non-public download endpoint");
        Exception? last=null;
        foreach(var address in addresses){var socket=new Socket(address.AddressFamily,SocketType.Stream,ProtocolType.Tcp);try{await socket.ConnectAsync(new IPEndPoint(address,context.DnsEndPoint.Port),ct);return new NetworkStream(socket,true);}catch(Exception e){last=e;socket.Dispose();}}
        throw new HttpRequestException("Download connection failed",last);
    }
    internal static Uri Address(string address){if(address.Length>4096||!Uri.TryCreate(address,UriKind.Absolute,out var uri)||uri.Scheme!="https"||uri.UserInfo.Length!=0||uri.Fragment.Length!=0||uri.Port!=443)throw new InvalidDataException("Use a public HTTPS URL without user info");return uri;}
    public async Task<HttpResponseMessage> SendAsync(Uri uri,HttpMethod method,long offset,string? validator,CancellationToken ct){
        for(int i=0;i<6;i++){
            Address(uri.AbsoluteUri);using var request=new HttpRequestMessage(method,uri);request.Headers.UserAgent.ParseAdd("MediaHub/2026.4.9.23");
            request.Headers.AcceptEncoding.ParseAdd("identity");
            if(offset>0){request.Headers.Range=new RangeHeaderValue(offset,null);request.Headers.TryAddWithoutValidation("If-Range",validator);}
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(30));
            var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            if((int)response.StatusCode is 301 or 302 or 303 or 307 or 308){var location=response.Headers.Location;response.Dispose();if(location==null)throw new HttpRequestException("Missing redirect location");uri=new Uri(uri,location);continue;}
            return response;
        }
        throw new HttpRequestException("Too many redirects");
    }
    internal static string FileName(HttpResponseMessage r,string fallback)=>(r.Content.Headers.ContentDisposition?.FileNameStar??r.Content.Headers.ContentDisposition?.FileName)?.Trim('"')??fallback;
    internal static bool IsTorrent(HttpResponseMessage r)=>string.Equals(r.Content.Headers.ContentType?.MediaType,"application/x-bittorrent",StringComparison.OrdinalIgnoreCase)||FileName(r,"").EndsWith(".torrent",StringComparison.OrdinalIgnoreCase);
    public static string? Validator(HttpResponseMessage r)=>r.Headers.ETag is {IsWeak:false} tag?tag.ToString():r.Content.Headers.LastModified?.ToString("R");
    public async Task<byte[]> TorrentAsync(Uri uri,CancellationToken ct){
        using var r=await SendAsync(uri,HttpMethod.Get,0,null,ct);r.EnsureSuccessStatusCode();
        if(r.Content.Headers.ContentLength>8*1024*1024)throw new InvalidDataException("Torrent too large");
        using var buffer=new MemoryStream();using var body=await r.Content.ReadAsStreamAsync(ct);var chunk=new byte[32768];
        while(true){using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);deadline.CancelAfter(TimeSpan.FromSeconds(30));int n=await body.ReadAsync(chunk,deadline.Token);if(n==0)break;if(buffer.Length+n>8*1024*1024)throw new InvalidDataException("Torrent too large");buffer.Write(chunk,0,n);}return buffer.ToArray();
    }
    public void Dispose()=>client.Dispose();
}
