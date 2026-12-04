using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
namespace MediaHub.Infrastructure;

public sealed record NearbyPeer(Guid DiscoveryId,string Name,string Endpoint,DateTimeOffset Expires);

// mDNS is only a hint for the UI, never an identity or authorization source.
// No public-key pin, device ID, pairing secret or filesystem path is advertised.
internal sealed class PeerDiscovery : IAsyncDisposable {
    const string Service="_mediahub._tcp.local";
    static readonly IPEndPoint Group=new(IPAddress.Parse("224.0.0.251"),5353);
    readonly Guid id=Guid.NewGuid();
    readonly string instance,host;
    readonly IPAddress address;readonly string name,endpoint;readonly int port;
    readonly UdpClient socket;
    readonly CancellationTokenSource lifetime=new();
    readonly Dictionary<Guid,NearbyPeer> nearby=[];
    readonly Action changed;
    readonly Task receive,announce;
    long sent,received,rejected;string lastError="";
    internal object Diagnostics=>new{sent=Interlocked.Read(ref sent),received=Interlocked.Read(ref received),rejected=Interlocked.Read(ref rejected),lastError};
    public NearbyPeer[] Nearby {get{lock(nearby)return nearby.Values.Where(p=>p.Expires>DateTimeOffset.UtcNow).OrderBy(p=>p.Name,StringComparer.OrdinalIgnoreCase).ToArray();}}
    public PeerDiscovery(IPAddress address,string name,string endpoint,Action changed){
        this.address=address;this.name=name;this.endpoint=endpoint;this.changed=changed;port=new Uri(endpoint).Port;
        instance=id.ToString("N")+"."+Service;host="mh-"+id.ToString("N")+".local";
        socket=new UdpClient(AddressFamily.InterNetwork);
        try{
            socket.ExclusiveAddressUse=false;socket.Client.SetSocketOption(SocketOptionLevel.Socket,SocketOptionName.ReuseAddress,true);
            socket.Client.Bind(new IPEndPoint(IPAddress.Any,5353));socket.JoinMulticastGroup(Group.Address,address);
            socket.Client.SetSocketOption(SocketOptionLevel.IP,SocketOptionName.MulticastInterface,address.GetAddressBytes());
            socket.Client.SetSocketOption(SocketOptionLevel.IP,SocketOptionName.MulticastTimeToLive,255);
            socket.MulticastLoopback=true;
            receive=Task.Run(Receive);announce=Task.Run(Announce);
        }catch{socket.Dispose();throw;}
    }
    static void U16(Stream stream,int value){Span<byte> b=stackalloc byte[2];BinaryPrimitives.WriteUInt16BigEndian(b,checked((ushort)value));stream.Write(b);}
    static void U32(Stream stream,uint value){Span<byte> b=stackalloc byte[4];BinaryPrimitives.WriteUInt32BigEndian(b,value);stream.Write(b);}
    static void Name(Stream stream,string value){foreach(var label in value.Split('.')){var bytes=Encoding.UTF8.GetBytes(label);if(bytes.Length is <1 or >63)throw new ArgumentException("Invalid DNS label");stream.WriteByte((byte)bytes.Length);stream.Write(bytes);}stream.WriteByte(0);}
    byte[] Query(){using var s=new MemoryStream();U16(s,0);U16(s,0);U16(s,1);U16(s,0);U16(s,0);U16(s,0);Name(s,Service);U16(s,12);U16(s,1);return s.ToArray();}
    byte[] Advertisement(uint ttl){
        using var s=new MemoryStream();U16(s,0);U16(s,0x8400);U16(s,0);U16(s,4);U16(s,0);U16(s,0);
        void Record(string owner,int type,Action<Stream> body){using var data=new MemoryStream();body(data);Name(s,owner);U16(s,type);U16(s,type==12?1:0x8001);U32(s,ttl);U16(s,(int)data.Length);data.Position=0;data.CopyTo(s);}
        Record(Service,12,d=>Name(d,instance));
        Record(instance,33,d=>{U16(d,0);U16(d,0);U16(d,port);Name(d,host);});
        Record(instance,16,d=>{
            string display=name;while(Encoding.UTF8.GetByteCount(display)>220)display=display[..^1];
            foreach(var text in new[]{"id="+id.ToString("N"),"major=1","name="+display,"endpoint="+endpoint}){var bytes=Encoding.UTF8.GetBytes(text);if(bytes.Length>255)throw new InvalidOperationException("DNS TXT quota");d.WriteByte((byte)bytes.Length);d.Write(bytes);}
        });
        Record(host,1,d=>d.Write(address.GetAddressBytes()));return s.ToArray();
    }
    async Task Send(byte[] packet,CancellationToken ct){await socket.SendAsync(packet,Group,ct);Interlocked.Increment(ref sent);}
    async Task Announce(){
        // A second process may bind just after our first announcement. Queries
        // in that same second can be legitimately rate-limited; startup repeats
        // avoid waiting a full30s cycle without removing the flood limit.
        int startup=0;
        try{while(!lifetime.IsCancellationRequested){await Send(Query(),lifetime.Token);await Send(Advertisement(60),lifetime.Token);await Task.Delay(TimeSpan.FromSeconds(startup++<2?1:30),lifetime.Token);}}
        catch(Exception e)when(e is OperationCanceledException or SocketException or ObjectDisposedException){if(e is SocketException se)lastError=se.SocketErrorCode.ToString();}
    }
    static string ReadName(byte[] packet,ref int at){
        int cursor=at,depth=0,consumed=0;bool jumped=false;var labels=new List<string>();
        while(true){
            if(cursor>=packet.Length||++depth>32)throw new InvalidDataException("Invalid DNS name");int length=packet[cursor++];
            if((length&0xc0)==0xc0){if(cursor>=packet.Length)throw new InvalidDataException("Invalid DNS pointer");int pointer=((length&63)<<8)|packet[cursor++];if(!jumped)at=cursor;jumped=true;cursor=pointer;continue;}
            if(length>63||cursor+length>packet.Length||consumed+length>255)throw new InvalidDataException("DNS name quota");
            if(length==0){if(!jumped)at=cursor;break;}consumed+=length+1;labels.Add(Encoding.UTF8.GetString(packet,cursor,length));cursor+=length;
        }return string.Join('.',labels);
    }
    async Task Receive(){
        long nextReply=0;
        try{while(!lifetime.IsCancellationRequested){
            var message=await socket.ReceiveAsync(lifetime.Token);Interlocked.Increment(ref received);if(message.RemoteEndPoint.Port!=5353||!PeerHttpClient.Lan(message.RemoteEndPoint.Address)||message.Buffer.Length is <12 or >4096){Interlocked.Increment(ref rejected);continue;}
            try{
                var b=message.Buffer;int questions=BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(4,2));int records=BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(6,2))+BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(8,2))+BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(10,2));
                if(questions>32||records>64)continue;int at=12;bool requested=false;
                for(int q=0;q<questions;q++){var owner=ReadName(b,ref at);if(at+4>b.Length)throw new InvalidDataException();int type=BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(at,2));at+=4;requested|=owner.Equals(Service,StringComparison.OrdinalIgnoreCase)&&type is 12 or 255;}
                for(int record=0;record<records;record++){
                    string owner=ReadName(b,ref at);if(at+10>b.Length)throw new InvalidDataException();int type=BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(at,2));uint ttl=BinaryPrimitives.ReadUInt32BigEndian(b.AsSpan(at+4,4));int length=BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(at+8,2));at+=10;int end=checked(at+length);if(end>b.Length)throw new InvalidDataException();
                    if(type==16&&owner.EndsWith("."+Service,StringComparison.OrdinalIgnoreCase)){
                        var txt=new Dictionary<string,string>(StringComparer.Ordinal);int read=at;
                        while(read<end){int size=b[read++];if(read+size>end)throw new InvalidDataException();string text=Encoding.UTF8.GetString(b,read,size);read+=size;int equals=text.IndexOf('=');if(equals<1||!txt.TryAdd(text[..equals],text[(equals+1)..]))throw new InvalidDataException();}
                        if(txt.GetValueOrDefault("major")=="1"&&Guid.TryParseExact(txt.GetValueOrDefault("id"),"N",out var peer)&&peer!=id&&peer!=Guid.Empty&&txt.TryGetValue("name",out var display)&&display.Length is >0 and <=120&&!display.Any(char.IsControl)&&txt.TryGetValue("endpoint",out var remote)){
                            PairInvitation.ValidateEndpoint(remote);var uri=new Uri(remote);if(IPAddress.TryParse(uri.DnsSafeHost,out var ip)&&ip.Equals(message.RemoteEndPoint.Address)){
                                lock(nearby){foreach(var expired in nearby.Where(p=>p.Value.Expires<=DateTimeOffset.UtcNow).Select(p=>p.Key).ToArray())nearby.Remove(expired);if(ttl==0)nearby.Remove(peer);else if(nearby.Count<128||nearby.ContainsKey(peer))nearby[peer]=new(peer,display,remote,DateTimeOffset.UtcNow.AddSeconds(Math.Min(ttl,120)));}changed();
                            }
                        }
                    }at=end;
                }
                if(requested&&(BinaryPrimitives.ReadUInt16BigEndian(b.AsSpan(2,2))&0x8000)==0&&Environment.TickCount64>=nextReply){nextReply=Environment.TickCount64+1000;await Send(Advertisement(60),lifetime.Token);}
            }catch(Exception e)when(e is InvalidDataException or SyncProtocolException or ArgumentException or OverflowException){Interlocked.Increment(ref rejected);lastError=e is SyncProtocolException pe?pe.Code:e.GetType().Name;}
        }}catch(Exception e)when(e is OperationCanceledException or SocketException or ObjectDisposedException){if(e is SocketException se)lastError=se.SocketErrorCode.ToString();}
    }
    public async ValueTask DisposeAsync(){
        lifetime.Cancel();try{using var timeout=new CancellationTokenSource(TimeSpan.FromMilliseconds(500));await Send(Advertisement(0),timeout.Token);}catch(Exception e)when(e is OperationCanceledException or SocketException or ObjectDisposedException){}
        socket.Dispose();await Task.WhenAll(receive,announce);lifetime.Dispose();
    }
}
