using System.Diagnostics;
using System.Text.Json.Nodes;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure;
using MediaHub.Infrastructure.Downloads;
static partial class DownloadChecks {
    public static IEnumerable<(string,Func<Task>)> QueueChecks(string temp){
        yield return ("generic_browser_urls_and_extensionless_torrents_have_no_site_binding",async()=>{
            Assert(WebAddress.TryNormalize(" example.org/path ",out var normalized)&&normalized=="https://example.org/path");Assert(WebAddress.TryNormalize("http://localhost:8765/",out _));
            foreach(var unsafeUrl in new[]{"javascript:alert(1)","file:///C:/test","data:text/html,test","https://u:p@example.org/","https://exam ple.org/"})Assert(!WebAddress.TryNormalize(unsafeUrl,out _));
            var path=Path.Combine(temp,"generic-metainfo");Directory.CreateDirectory(path);var seed=Path.Combine(path,"owned.bin");await File.WriteAllBytesAsync(seed,[1,2,3]);var meta=Path.Combine(path,"owned.torrent");await new MonoTorrent.TorrentCreator(MonoTorrent.TorrentType.V1Only){PieceLength=16384}.CreateAsync(new MonoTorrent.TorrentFileSource(seed),meta);var bytes=await File.ReadAllBytesAsync(meta);
            await using var db=new SqliteProfile(Path.Combine(path,"profile"));var transport=new HttpFixture(bytes){MediaType="application/x-bittorrent"};await using var service=await DownloadManager.OpenAsync(db,new DownloadHttp(transport));
            var first=await service.PrepareAsync(new(Address:"https://one.invalid/download?id=123"),default);Assert(first.Success&&first.Value!.Files.Count==1,first.Error?.Message??"");
            transport.MediaType="application/octet-stream";transport.Disposition="owned.torrent";var second=await service.PrepareAsync(new(Address:"https://two.invalid/get/opaque-hash"),default);Assert(second.Success&&second.Value!.Files.Count==1);
            Assert((await service.PrepareAsync(new(new("old-provider","id","")),default)).Error?.Code=="unsupported");Assert((await service.ListAsync(default)).Value!.Count==0);
        });
        yield return ("download_network_deadline_waits_for_network_and_explicit_retry_completes",async()=>{
            var path=Path.Combine(temp,"download-timeout");Directory.CreateDirectory(path);await using var db=new SqliteProfile(Path.Combine(path,"profile"));var transport=new HttpFixture([1,2,3]){TimeoutGet=true};await using var service=await DownloadManager.OpenAsync(db,new DownloadHttp(transport));var root=await service.RegisterRootAsync(path);
            var job=await Enqueue(service,root,"https://fixture.invalid/retry.bin");await Until(async()=>(await Entry(service,job.Id)).Job.State==JobState.WaitingNetwork);var waiting=(await Entry(service,job.Id)).Job;Assert(waiting.Error?.Code=="network-unavailable"&&waiting.Error.Retryable);
            transport.TimeoutGet=false;Assert((await service.ControlAsync(new(Guid.NewGuid(),waiting.Version),job.Id,"resume",default)).Success);await Until(async()=>(await Entry(service,job.Id)).Job.State==JobState.Completed);Assert((await File.ReadAllBytesAsync(Path.Combine((await Entry(service,job.Id)).Destination,"retry.bin"))).SequenceEqual(new byte[]{1,2,3}));
        });
        yield return ("download_two_active_jobs_share_rate_and_deleted_target_blocks_enqueue",async()=>{
            var path=Path.Combine(temp,"download-concurrent");Directory.CreateDirectory(path);await using var db=new SqliteProfile(Path.Combine(path,"profile"));await using var service=await DownloadManager.OpenAsync(db,new DownloadHttp(new HttpFixture(new byte[512*1024])));var root=await service.RegisterRootAsync(path);
            await service.LimitsAsync(new(2,128,128),default);var timer=Stopwatch.StartNew();var first=await Enqueue(service,root,"https://fixture.invalid/first.bin");var second=await Enqueue(service,root,"https://fixture.invalid/second.bin");
            await Until(async()=>(await service.ListAsync(default)).Value!.All(e=>e.Job.State==JobState.Completed));Assert(timer.Elapsed.TotalSeconds>=6,"Aggregate128KiB/s limit was bypassed");
            var empty=Path.Combine(path,"empty-target");Directory.CreateDirectory(empty);var target=await service.RegisterRootAsync(empty);var draft=(await service.PrepareAsync(new(Address:"https://fixture.invalid/third.bin"),default)).Value!;
            Assert((await service.PlanAsync(draft.Id,["missing"],target.Root,default)).Error?.Code=="invalid-input");var plan=(await service.PlanAsync(draft.Id,["0"],target.Root,default)).Value!;
            Assert((await service.EnqueueAsync(new(Guid.NewGuid(),""),plan.Id,"wrong digest",default)).Error?.Code=="stale-plan");
            Assert(Path.GetFullPath(empty).StartsWith(Path.GetFullPath(path)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase));Directory.Delete(empty,false);
            Assert(!(await service.EnqueueAsync(new(Guid.NewGuid(),""),plan.Id,plan.Digest,default)).Success);Assert((await service.ListAsync(default)).Value!.Count==2);
        });
        yield return ("download_finalization_recovery_verifies_receipt_and_refuses_changed_file",async()=>{
            var path=Path.Combine(temp,"download-finalization");Directory.CreateDirectory(path);await using var db=new SqliteProfile(Path.Combine(path,"profile"));var service=await DownloadManager.OpenAsync(db,new DownloadHttp(new HttpFixture(new byte[1024])));
            var root=await service.RegisterRootAsync(path);var job=await Enqueue(service,root,"https://fixture.invalid/final.bin");await Until(async()=>(await Entry(service,job.Id)).Job.State==JobState.Completed);var entry=await Entry(service,job.Id);await service.DisposeAsync();
            async Task Interrupted(){var state=JsonNode.Parse((await db.ReadDownloadsAsync())!)!;state["Jobs"]![0]!["Status"]=(int)JobState.Finalizing;await db.WriteDownloadsAsync(state.ToJsonString());}
            await Interrupted();var transport=new HttpFixture([1]);service=await DownloadManager.OpenAsync(db,new DownloadHttp(transport));await Until(async()=>(await Entry(service,job.Id)).Job.State==JobState.Completed);Assert(transport.Ranges.Count==0);await service.DisposeAsync();
            await File.WriteAllBytesAsync(Path.Combine(entry.Destination,"final.bin"),[99]);await Interrupted();service=await DownloadManager.OpenAsync(db,new DownloadHttp(new HttpFixture([1])));
            try{await Until(async()=>(await Entry(service,job.Id)).Job.State==JobState.Failed);Assert((await Entry(service,job.Id)).Job.Error?.Code=="invalid-input");}finally{await service.DisposeAsync();}
        });
    }
}
