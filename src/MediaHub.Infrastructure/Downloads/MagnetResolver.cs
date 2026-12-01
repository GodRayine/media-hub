using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using MonoTorrent;
using MonoTorrent.Client;
namespace MediaHub.Infrastructure.Downloads;

// MetadataMode in the pinned MonoTorrent3.0.2 trusts the peer's advertised
// metadata_size before allocating. Resolve unknown magnets in a separate,
// heap-bounded process; the UI and queue never allocate that peer-sized buffer.
public static class MagnetResolver {
    internal static MagnetLink Parse(string address){
        if(address.Length>8192||address.Any(char.IsControl)||!MagnetLink.TryParse(address,out var link)||link.Webseeds.Count>0||link.AnnounceUrls.Count>32)throw new InvalidDataException("Invalid magnet link");
        ValidateTrackers(link.AnnounceUrls);return link;
    }
    internal static void ValidateTrackers(IEnumerable<string> trackers){foreach(var tracker in trackers){if(tracker.Length>4096||!Uri.TryCreate(tracker,UriKind.Absolute,out var uri)||uri.UserInfo.Length!=0||uri.Scheme is not ("http" or "https" or "udp"))throw new InvalidDataException("Invalid tracker");var addresses=System.Net.Dns.GetHostAddresses(uri.DnsSafeHost);if(addresses.Length==0||addresses.Any(a=>!DownloadHttp.Public(a)))throw new InvalidDataException("Private tracker endpoint");}}
    internal static async Task<byte[]> ResolveAsync(string address,string cache,CancellationToken ct,string? testPeer=null){
        ct.ThrowIfCancellationRequested();var link=Parse(address);var start=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
        if(Path.GetFileNameWithoutExtension(Environment.ProcessPath!).Equals("dotnet",StringComparison.OrdinalIgnoreCase))start.ArgumentList.Add(Assembly.GetEntryAssembly()!.Location);
        start.ArgumentList.Add("--resolve-magnet");if(testPeer!=null)start.ArgumentList.Add(testPeer);
        start.Environment["DOTNET_GCHeapHardLimit"]="10000000"; // Hex:256MiB managed heap.
        using var child=Process.Start(start)??throw new IOException("Could not start metadata resolver");
        await child.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new Request(address,cache)));
        using var registration=ct.Register(()=>{try{child.StandardInput.WriteLine("cancel");child.StandardInput.Flush();}catch(IOException){}catch(InvalidOperationException){}});
        var discardedErrors=Task.Run(async()=>{var chars=new char[4096];while(await child.StandardError.ReadAsync(chars)>0){}});
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(90));
        using var memory=new MemoryStream();var stream=child.StandardOutput.BaseStream;var buffer=new byte[32768];
        while(true){int n=await stream.ReadAsync(buffer,deadline.Token);if(n==0)break;if(memory.Length+n>8*1024*1024)throw new InvalidDataException("Metadata exceeds limit");memory.Write(buffer,0,n);}
        await child.WaitForExitAsync();await discardedErrors;ct.ThrowIfCancellationRequested();
        if(child.ExitCode!=0)throw new HttpRequestException("Magnet metadata unavailable or exceeded resource limit");var bytes=memory.ToArray();TorrentEnvelope.Validate(bytes);var torrent=await Torrent.LoadAsync(bytes);
        if(link.InfoHashes.V1 is {} v1&&!torrent.InfoHashes.Contains(v1)||link.InfoHashes.V2 is {} v2&&!torrent.InfoHashes.Contains(v2))throw new InvalidDataException("Magnet infohash mismatch");return bytes;
    }
    sealed record Request(string Address,string Cache);
    // Called before Avalonia/profile startup. stdin:one request, optional 'cancel'.
    // This entry point never starts a payload download or exposes an app service.
    public static async Task<int> RunChildAsync(Func<EngineSettings,ClientEngine>? factory=null){
        using var hardDeadline=new Timer(_=>Environment.Exit(4),null,TimeSpan.FromSeconds(75),Timeout.InfiniteTimeSpan);
        try{
            var line=await Console.In.ReadLineAsync();if(line==null||line.Length>16384)return 2;var request=JsonSerializer.Deserialize<Request>(line)??throw new InvalidDataException();var link=Parse(request.Address);
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(60));
            _=Task.Run(async()=>{if(await Console.In.ReadLineAsync()=="cancel"){timeout.Cancel();hardDeadline.Change(TimeSpan.FromSeconds(5),Timeout.InfiniteTimeSpan);}});
            var settings=new EngineSettingsBuilder{CacheDirectory=request.Cache,AllowPortForwarding=false,AllowLocalPeerDiscovery=false,AutoSaveLoadDhtCache=false,AutoSaveLoadFastResume=false,AutoSaveLoadMagnetLinkMetadata=false,MaximumConnections=24,ListenEndPoints=new(){["ipv4"]=new(System.Net.IPAddress.Any,0)},DhtEndPoint=new(System.Net.IPAddress.Any,0),MaximumDownloadRate=0,MaximumUploadRate=0}.ToSettings();
            var budget=new TransferBandwidth();budget.Set(256,32);using var engine=factory?.Invoke(settings)??new ClientEngine(settings,budget.Factories());
            var pending=engine.DownloadMetadataAsync(link,timeout.Token);

            var bytes=await pending;if(bytes.Length>8*1024*1024)return 3;await Console.OpenStandardOutput().WriteAsync(bytes);return 0;
        }catch(Exception){return 3;}
    }
}
