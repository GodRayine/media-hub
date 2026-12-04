using System.Globalization;
using System.Net;
using System.Text;
namespace MediaHub.Infrastructure;

public sealed partial class PeerHttpClient {
    internal async Task<(PeerTlsConnection Connection,PeerHttp.Head Head)> OpenAssetAsync(string endpoint,string pin,PeerFile file,long offset,CancellationToken ct){
        PairInvitation.ValidateEndpoint(endpoint);
        if(!Guid.TryParseExact(file.Root,"N",out var id)||id==Guid.Empty||file.Sha256.Length!=64||!file.Sha256.All(char.IsAsciiHexDigit)||offset<0)throw new SyncProtocolException("invalid-asset");
        long total=SyncWire.Counter(file.Bytes,true);if(offset>=total)throw new SyncProtocolException("range-not-satisfiable");
        var uri=new Uri(endpoint);using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);timeout.CancelAfter(TimeSpan.FromSeconds(30));
        var addresses=await Dns.GetHostAddressesAsync(uri.DnsSafeHost,timeout.Token);
        var address=addresses.FirstOrDefault(ip=>Lan(ip)||allowLoopback&&IPAddress.IsLoopback(ip))??throw new SyncProtocolException("peer-outside-lan");
        var connection=await transport.ConnectAsync(address.ToString(),uri.Port,pin,timeout.Token);
        try{
            string target="/peer/v1/assets/"+file.Sha256+"?root="+file.Root;
            string request="GET "+target+" HTTP/1.1\r\nHost: "+uri.Authority+"\r\nContent-Length: 0\r\nRange: bytes="+offset.ToString(CultureInfo.InvariantCulture)+"-\r\nIf-Range: \""+file.Sha256+"\"\r\nConnection: close\r\n\r\n";
            await connection.Stream.WriteAsync(Encoding.ASCII.GetBytes(request),timeout.Token);await connection.Stream.FlushAsync(timeout.Token);
            var head=await PeerHttp.ReadHead(connection.Stream,total,timeout.Token);
            var first=head.Start.Split(' ');
            if(first.Length<2||first[0]!="HTTP/1.1"||first[1]!="206"||head.Length!=total-offset||head.Headers.GetValueOrDefault("ETag")!="\""+file.Sha256+"\""||head.Headers.GetValueOrDefault("X-Asset-Bytes")!=file.Bytes||head.Headers.GetValueOrDefault("Content-Range")!="bytes "+offset.ToString(CultureInfo.InvariantCulture)+"-"+(total-1).ToString(CultureInfo.InvariantCulture)+"/"+file.Bytes)throw new SyncProtocolException(first.Length>1&&first[1]=="403"?"grant-denied":"asset-changed-or-unavailable");
            return(connection,head);
        }catch{await connection.DisposeAsync();throw;}
    }
}

// Only bounded blocks are retained. Each seek creates an authenticated Range
// request; If-Range and the complete response manifest are checked before any
// bytes are exposed to a decoder or appended to a resumable partial file.
public sealed class PeerRemoteAssetStream : Stream {
    readonly PeerHttpClient client;readonly string endpoint,pin;readonly PeerFile file;
    readonly CancellationTokenSource lifetime;
    readonly SemaphoreSlim gate=new(1,1);
    PeerTlsConnection? connection;byte[] prefix=[];int prefixAt,disposed;long position;
    readonly CancellationTokenRegistration revoked;
    internal PeerRemoteAssetStream(PeerHttpClient client,string endpoint,string pin,PeerFile file,CancellationToken ct,CancellationToken hostStop=default,CancellationToken callerStop=default){
        this.client=client;this.endpoint=endpoint;this.pin=pin;this.file=file;lifetime=CancellationTokenSource.CreateLinkedTokenSource(ct,hostStop,callerStop);
        Length=SyncWire.Counter(file.Bytes,true);revoked=lifetime.Token.Register(()=>connection?.Abort());
    }
    public override bool CanRead=>!lifetime.IsCancellationRequested;
    public override bool CanSeek=>CanRead;
    public override bool CanWrite=>false;
    public override long Length {get;}
    internal async Task InitializeAsync(CancellationToken ct){
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct,lifetime.Token);await gate.WaitAsync(stop.Token);
        try{if(Length<=0)throw new SyncProtocolException("invalid-asset");var opened=await client.OpenAssetAsync(endpoint,pin,file,0,stop.Token);connection=opened.Connection;prefix=opened.Head.Prefix;prefixAt=0;stop.Token.ThrowIfCancellationRequested();}
        catch{if(connection!=null){await connection.DisposeAsync();connection=null;}throw;}finally{gate.Release();}
    }
    public override long Position {get=>position;set=>Seek(value,SeekOrigin.Begin);}
    public override long Seek(long offset,SeekOrigin origin){
        gate.Wait(lifetime.Token);try{
            long next=checked((origin switch{SeekOrigin.Begin=>0,SeekOrigin.Current=>position,SeekOrigin.End=>Length,_=>throw new ArgumentOutOfRangeException(nameof(origin))})+offset);
            if(next<0||next>Length)throw new IOException("Seek outside asset");
            if(next!=position){connection?.DisposeAsync().AsTask().GetAwaiter().GetResult();connection=null;prefix=[];prefixAt=0;position=next;}return position;
        }finally{gate.Release();}
    }
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken cancellationToken=default){
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken,lifetime.Token);await gate.WaitAsync(stop.Token);
        try{
            stop.Token.ThrowIfCancellationRequested();if(buffer.Length==0||position==Length)return 0;
            if(connection==null){var opened=await client.OpenAssetAsync(endpoint,pin,file,position,stop.Token);connection=opened.Connection;prefix=opened.Head.Prefix;prefixAt=0;}
            int count=(int)Math.Min(Math.Min(buffer.Length,1024*1024),Length-position),read;
            if(prefixAt<prefix.Length){read=Math.Min(count,prefix.Length-prefixAt);prefix.AsMemory(prefixAt,read).CopyTo(buffer);prefixAt+=read;}
            else{using var idle=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);idle.CancelAfter(TimeSpan.FromSeconds(30));read=await connection.Stream.ReadAsync(buffer[..count],idle.Token);if(read==0)throw new IOException("Truncated peer asset");}
            position+=read;return read;
        }catch{if(connection!=null){await connection.DisposeAsync();connection=null;}prefix=[];prefixAt=0;throw;}
        finally{gate.Release();}
    }
    public override int Read(byte[] buffer,int offset,int count)=>ReadAsync(buffer.AsMemory(offset,count)).AsTask().GetAwaiter().GetResult();
    public override Task<int> ReadAsync(byte[] buffer,int offset,int count,CancellationToken cancellationToken)=>ReadAsync(buffer.AsMemory(offset,count),cancellationToken).AsTask();
    public override void Flush(){}
    public override void SetLength(long value)=>throw new NotSupportedException();
    public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
    protected override void Dispose(bool disposing){if(disposing)DisposeAsync().AsTask().GetAwaiter().GetResult();base.Dispose(disposing);}
    public override async ValueTask DisposeAsync(){if(Interlocked.Exchange(ref disposed,1)!=0)return;lifetime.Cancel();await gate.WaitAsync();try{if(connection!=null){await connection.DisposeAsync();connection=null;}revoked.Dispose();lifetime.Dispose();}finally{gate.Release();}GC.SuppressFinalize(this);}
}
