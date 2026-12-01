using MonoTorrent;
using MonoTorrent.Dht;
using MonoTorrent.Connections.Dht;
// Test-only discovery supplies a local real TCP seeder to the subprocess.
sealed class MetadataPeers(string peer):IDhtEngine {
    public event EventHandler<PeersFoundEventArgs>? PeersFound;
    public event EventHandler StateChanged {add{}remove{}}
    public TimeSpan AnnounceInterval=>TimeSpan.FromMinutes(10);
    public TimeSpan MinimumAnnounceInterval=>TimeSpan.FromMinutes(1);
    public bool Disposed {get;private set;}
    public ITransferMonitor Monitor {get;}=new ZeroMonitor();
    public int NodeCount=>1;
    public DhtState State=>DhtState.Ready;
    public void Add(IEnumerable<ReadOnlyMemory<byte>> nodes){}
    public void Announce(InfoHash hash,int port){}
    public void GetPeers(InfoHash hash)=>PeersFound?.Invoke(this,new(hash,[new PeerInfo(new Uri(peer))]));
    public Task<ReadOnlyMemory<byte>> SaveNodesAsync()=>Task.FromResult(ReadOnlyMemory<byte>.Empty);
    public Task SetListenerAsync(IDhtListener listener)=>Task.CompletedTask;
    public Task StartAsync()=>Task.CompletedTask;
    public Task StartAsync(ReadOnlyMemory<byte> nodes)=>Task.CompletedTask;
    public Task StopAsync()=>Task.CompletedTask;
    public void Dispose()=>Disposed=true;
    sealed class ZeroMonitor:ITransferMonitor {public long BytesSent=>0;public long BytesReceived=>0;public long DownloadRate=>0;public long UploadRate=>0;}
}
