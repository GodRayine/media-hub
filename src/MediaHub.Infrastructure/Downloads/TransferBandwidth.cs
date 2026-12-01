using System.Diagnostics;
using System.Net;
using MonoTorrent;
using MonoTorrent.Connections;
using MonoTorrent.Connections.Peer;
using ReusableTasks;
namespace MediaHub.Infrastructure.Downloads;

// One host budget across HTTP and every torrent connection, including incoming
// peers. MonoTorrent still owns protocol, encryption, pieces and verification.
internal sealed class TransferBandwidth {
    internal sealed class Bucket {
        readonly object gate=new();double tokens;long last=Stopwatch.GetTimestamp();int rate;
        public void Set(int kib){lock(gate){rate=checked(kib*1024);tokens=Math.Min(tokens,Math.Max(16384,rate));last=Stopwatch.GetTimestamp();}}
        public async Task WaitAsync(int bytes,CancellationToken ct){while(true){
            double delay;lock(gate){if(rate==0)return;long now=Stopwatch.GetTimestamp();tokens=Math.Min(Math.Max(16384,rate),tokens+(now-last)/(double)Stopwatch.Frequency*rate);last=now;if(tokens>=bytes){tokens-=bytes;return;}delay=Math.Clamp((bytes-tokens)/rate*1000,1,100);}
            await Task.Delay(TimeSpan.FromMilliseconds(delay),ct);
        }}
    }
    public Bucket Down {get;}=new();public Bucket Up {get;}=new();
    public void Set(int down,int up){Down.Set(down);Up.Set(up);}
    public Factories Factories()=>MonoTorrent.Factories.Default
        .WithPeerConnectionCreator("ipv4",uri=>new Connection(MonoTorrent.Factories.Default.CreatePeerConnection(uri)!,this))
        .WithPeerConnectionCreator("ipv6",uri=>new Connection(MonoTorrent.Factories.Default.CreatePeerConnection(uri)!,this))
        .WithPeerConnectionListenerCreator(endpoint=>new Listener(MonoTorrent.Factories.Default.CreatePeerConnectionListener(endpoint),this));
    sealed class Connection(IPeerConnection inner,TransferBandwidth budget):IPeerConnection {
        readonly CancellationTokenSource closed=new();
        public ReadOnlyMemory<byte> AddressBytes=>inner.AddressBytes;
        public bool CanReconnect=>inner.CanReconnect;public bool Disposed=>inner.Disposed;public IPEndPoint? EndPoint=>inner.EndPoint;public bool IsIncoming=>inner.IsIncoming;public Uri Uri=>inner.Uri;
        public ReusableTask ConnectAsync()=>inner.ConnectAsync();
        public async ReusableTask<int> ReceiveAsync(Memory<byte> buffer){var token=closed.Token;int n=await inner.ReceiveAsync(buffer[..Math.Min(buffer.Length,16384)]);await budget.Down.WaitAsync(n,token);return n;}
        public async ReusableTask<int> SendAsync(Memory<byte> buffer){var token=closed.Token;var chunk=buffer[..Math.Min(buffer.Length,16384)];await budget.Up.WaitAsync(chunk.Length,token);return await inner.SendAsync(chunk);}
        public void Dispose(){closed.Cancel();inner.Dispose();}
    }
    sealed class Listener:IPeerConnectionListener {
        readonly IPeerConnectionListener inner;readonly TransferBandwidth budget;
        public Listener(IPeerConnectionListener inner,TransferBandwidth budget){this.inner=inner;this.budget=budget;inner.ConnectionReceived+=Received;}
        void Received(object? sender,PeerConnectionEventArgs args)=>ConnectionReceived?.Invoke(this,new(new Connection(args.Connection,budget),args.InfoHash));
        public IPEndPoint? LocalEndPoint=>inner.LocalEndPoint;public IPEndPoint PreferredLocalEndPoint=>inner.PreferredLocalEndPoint;public ListenerStatus Status=>inner.Status;
        public event EventHandler<PeerConnectionEventArgs>? ConnectionReceived;
        public event EventHandler<EventArgs> StatusChanged {add=>inner.StatusChanged+=value;remove=>inner.StatusChanged-=value;}
        public void Start()=>inner.Start();public void Stop()=>inner.Stop();
    }
}
