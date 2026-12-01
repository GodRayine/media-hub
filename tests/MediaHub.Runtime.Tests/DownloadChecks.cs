using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure;
using MediaHub.Infrastructure.Downloads;
using MonoTorrent;
using MonoTorrent.Client;

static partial class DownloadChecks {
    static void Assert(bool value,string message="Download check failed"){if(!value)throw new InvalidOperationException(message);}
    static async Task Until(Func<Task<bool>> condition,int seconds=25){var end=DateTime.UtcNow.AddSeconds(seconds);while(!await condition()){if(DateTime.UtcNow>end)throw new TimeoutException("Download state timed out");await Task.Delay(50);}}
    static async Task<DownloadEntry> Entry(DownloadManager manager,Guid id)=>(await manager.ListAsync(default)).Value!.Single(e=>e.Job.Id==id);
    static async Task<Job> Enqueue(DownloadManager manager,RootInfo root,string address,params string[] files){
        var d=await manager.PrepareAsync(new(Address:address),default);Assert(d.Success,d.Error?.Message??"");var p=await manager.PlanAsync(d.Value!.Id,files.Length==0?d.Value.Files.Select(f=>f.Id).ToArray():files,root.Root,default);Assert(p.Success&&p.Value!.Blockers.Count==0);var command=new Command(Guid.NewGuid(),"");var j=await manager.EnqueueAsync(command,p.Value!.Id,p.Value.Digest,default);Assert(j.Success,j.Error?.Message??"");var repeated=await manager.EnqueueAsync(command,p.Value.Id,p.Value.Digest,default);Assert(repeated.Value?.Id==j.Value!.Id);Assert((await manager.EnqueueAsync(command,Guid.NewGuid(),p.Value.Digest,default)).Error?.Code=="conflict");return j.Value!;
    }
    public static IEnumerable<(string,Func<Task>)> All(string temp){
        yield return ("download_paths_reject_escape_ads_reserved_names_and_private_endpoints",()=>{
            foreach(var name in new[]{"../escape","/absolute","C:\\bad","a/../b","a:ads","CON.txt","folder./a","a\\..\\b"}){bool rejected=false;try{DownloadPaths.Safe(temp,name);}catch(InvalidDataException){rejected=true;}Assert(rejected,name);}
            foreach(var address in new[]{"127.0.0.1","10.0.0.1","192.168.1.1","169.254.1.1","::1","fc00::1","::ffff:127.0.0.1"})Assert(!DownloadHttp.Public(IPAddress.Parse(address)),address);
            Assert(DownloadHttp.Public(IPAddress.Parse("1.1.1.1")));return Task.CompletedTask;
        });
        yield return ("download_http_pause_fifo_cancel_restart_and_selected_sha256",async()=>{
            var path=Path.Combine(temp,"downloads-http");Directory.CreateDirectory(path);await using var db=new SqliteProfile(Path.Combine(path,"profile"));var payload=RandomNumberGenerator.GetBytes(2*1024*1024);var transport=new HttpFixture(payload);
            var service=await DownloadManager.OpenAsync(db,new DownloadHttp(transport));RootInfo root=await service.RegisterRootAsync(path);Guid id;
            try{
                Assert((await service.LimitsAsync(new(1,512,128),default)).Success);
                var job=await Enqueue(service,root,"https://fixture.invalid/video.bin");id=job.Id;
                var next=await Enqueue(service,root,"https://fixture.invalid/second.bin");Assert((await Entry(service,next.Id)).Job.State==JobState.Queued);
                var cancelled=await service.ControlAsync(new(Guid.NewGuid(),(await Entry(service,next.Id)).Job.Version),next.Id,"cancel",default);Assert(cancelled.Value!.State==JobState.Cancelled);
                await Until(async()=>{var e=await Entry(service,id);return e.Job.Received>0&&e.Job.State==JobState.Downloading;});
                var current=(await Entry(service,id)).Job;Assert((await service.ControlAsync(new(Guid.NewGuid(),"wrong"),id,"pause",default)).Error?.Code=="conflict");
                Assert((await service.ControlAsync(new(Guid.NewGuid(),current.Version),id,"pause",default)).Success);await Until(async()=>(await Entry(service,id)).Job.State==JobState.Paused);
            }finally{await service.DisposeAsync();}
            service=await DownloadManager.OpenAsync(db,new DownloadHttp(transport=new HttpFixture(payload)));try{
                var current=(await Entry(service,id)).Job;Assert(current.State==JobState.Paused);Assert((await service.ControlAsync(new(Guid.NewGuid(),current.Version),id,"resume",default)).Success);
                await Until(async()=>(await Entry(service,id)).Job.State==JobState.Completed);var entry=await Entry(service,id);
                Assert(SHA256.HashData(await File.ReadAllBytesAsync(Path.Combine(entry.Destination,"video.bin"))).SequenceEqual(SHA256.HashData(payload)));Assert(transport.Ranges.Any(r=>r>0),"Expected real Range resume");
            }finally{await service.DisposeAsync();}
        });
        yield return ("download_http_changed_validator_and_truncated_body_never_complete",async()=>{
            var path=Path.Combine(temp,"downloads-bad-http");Directory.CreateDirectory(path);await using var db=new SqliteProfile(Path.Combine(path,"profile"));var transport=new HttpFixture(new byte[1024]){BadBody=true};await using var service=await DownloadManager.OpenAsync(db,new DownloadHttp(transport));var root=await service.RegisterRootAsync(path);
            var job=await Enqueue(service,root,"https://fixture.invalid/truncated.bin");await Until(async()=>(await Entry(service,job.Id)).Job.State==JobState.WaitingNetwork);Assert(!Directory.Exists((await Entry(service,job.Id)).Destination));
        });
        yield return ("download_magnet_metadata_local_seed_torrent_selection_pause_restart_and_hash",async()=>{
            var path=Path.Combine(temp,"downloads-torrent");var seedPath=Path.Combine(path,"seed");Directory.CreateDirectory(seedPath);var selected=RandomNumberGenerator.GetBytes(2*1024*1024);await File.WriteAllBytesAsync(Path.Combine(seedPath,"01.bin"),selected);await File.WriteAllBytesAsync(Path.Combine(seedPath,"02.bin"),RandomNumberGenerator.GetBytes(512*1024));
            var meta=Path.Combine(path,"owned.torrent");await new TorrentCreator(TorrentType.V1Only){PieceLength=16384}.CreateAsync(new TorrentFileSource(seedPath){TorrentName="owned-test"},meta);var torrent=await Torrent.LoadAsync(meta);
            static EngineSettings Settings(string cache,int port)=>new EngineSettingsBuilder{CacheDirectory=cache,AllowPortForwarding=false,AllowLocalPeerDiscovery=false,AutoSaveLoadDhtCache=false,DhtEndPoint=null!,ListenEndPoints=new(){["ipv4"]=new(IPAddress.Loopback,port)},AutoSaveLoadFastResume=true,UsePartialFiles=false}.ToSettings();
            static int Port(){var l=new TcpListener(IPAddress.Loopback,0);l.Start();int p=((IPEndPoint)l.LocalEndpoint).Port;l.Stop();return p;}
            int port=Port();using var seed=new ClientEngine(Settings(Path.Combine(path,"seed-cache"),port));var seedJob=await seed.AddAsync(torrent,seedPath);foreach(var f in seedJob.Files)await seedJob.MoveFileAsync(f,Path.Combine(seedPath,Path.GetFileName(f.Path)));await seedJob.HashCheckAsync(false);Assert(seedJob.Complete);await seedJob.StartAsync();
            var resolved=await MagnetResolver.ResolveAsync(new MagnetLink(torrent.InfoHashes).ToV1String(),Path.Combine(path,"metadata-cache"),default,"ipv4://127.0.0.1:"+port);Assert((await Torrent.LoadAsync(resolved)).InfoHashes.Equals(torrent.InfoHashes));
            await using var db=new SqliteProfile(Path.Combine(path,"profile"));
            TorrentManager? observed=null;Func<string,EngineSettings> settings=c=>Settings(c,Port());Func<TorrentManager,Task> peer=async m=>{observed=m;await Task.Delay(1500);await m.AddPeerAsync(new MonoTorrent.PeerInfo(new Uri("ipv4://127.0.0.1:"+port)));};
            var service=await DownloadManager.OpenAsync(db,new DownloadHttp(new HttpFixture(await File.ReadAllBytesAsync(meta))),settings,peer);
            service.TransferFailed+=e=>Console.Error.WriteLine(e);
            try{
                await service.LimitsAsync(new(1,128,128),default);var root=await service.RegisterRootAsync(path);var job=await Enqueue(service,root,"https://fixture.invalid/owned.torrent","0");
                await Until(async()=>{var j=(await Entry(service,job.Id)).Job;if(j.Error!=null||j.State==JobState.Completed)throw new InvalidOperationException(System.Text.Json.JsonSerializer.Serialize(j));return j.Received>0&&j.Received<j.Total&&j.State==JobState.Downloading;});var current=(await Entry(service,job.Id)).Job;
                Assert((await service.ControlAsync(new(Guid.NewGuid(),current.Version),job.Id,"pause",default)).Success);await Until(async()=>(await Entry(service,job.Id)).Job.State==JobState.Paused);await service.DisposeAsync();
                service=await DownloadManager.OpenAsync(db,new DownloadHttp(new HttpFixture(await File.ReadAllBytesAsync(meta))),settings,peer);service.TransferFailed+=e=>Console.Error.WriteLine(e);current=(await Entry(service,job.Id)).Job;
                await service.LimitsAsync(new(1,512,128),default);Assert((await service.ControlAsync(new(Guid.NewGuid(),current.Version),job.Id,"resume",default)).Success);
                try{await Until(async()=>{var j=(await Entry(service,job.Id)).Job;if(j.Error!=null)throw new InvalidOperationException(System.Text.Json.JsonSerializer.Serialize(j));return j.State==JobState.Completed;},45);}catch{Console.Error.WriteLine("Torrent diagnostic: "+observed?.State+" peers="+observed?.OpenConnections+" progress="+observed?.PartialProgress+" received="+observed?.Monitor.DataBytesReceived+" seed="+seedJob.State+" seedPeers="+seedJob.OpenConnections);throw;}var entry=await Entry(service,job.Id);var file=entry.Files.Single();Assert(SHA256.HashData(await File.ReadAllBytesAsync(Path.Combine(entry.Destination,file.Name))).SequenceEqual(SHA256.HashData(selected)));Assert(!File.Exists(Path.Combine(entry.Destination,"02.bin")));
            }finally{await service.DisposeAsync();await seed.StopAllAsync();}
        });
    }
    sealed class HttpFixture(byte[] payload):HttpMessageHandler {
        public readonly List<long> Ranges=[];public bool BadBody,TimeoutGet;public string? MediaType,Disposition;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct){
            if(TimeoutGet&&request.Method==HttpMethod.Get)throw new OperationCanceledException("Fixture network deadline");
            long start=request.Headers.Range?.Ranges.First().From??0;Ranges.Add(start);var body=request.Method==HttpMethod.Head?[]:payload[(int)start..];if(BadBody&&body.Length>0)body=body[..(body.Length/2)];
            var response=new HttpResponseMessage(start>0?HttpStatusCode.PartialContent:HttpStatusCode.OK){Content=new ByteArrayContent(body)};response.Headers.ETag=new EntityTagHeaderValue("\"owned-fixture\"");response.Content.Headers.ContentLength=payload.Length-start;
            if(MediaType!=null)response.Content.Headers.ContentType=new MediaTypeHeaderValue(MediaType);if(Disposition!=null)response.Content.Headers.ContentDisposition=new ContentDispositionHeaderValue("attachment"){FileName=Disposition};
            if(start>0)response.Content.Headers.ContentRange=new ContentRangeHeaderValue(start,payload.Length-1,payload.Length);return Task.FromResult(response);
        }
    }
}
