using System.Text.Json;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure;
using MediaHub.Infrastructure.Downloads;

// Selective release scenario preparation: real default HTTPS backend. The native
// host subsequently resumes this durable job while its real VLC surface plays.
static class ReleaseSoak {
    public static async Task Torrent(string root,string report){
        try{
            var scenario=DownloadChecks.All(root).Single(t=>t.Item1=="download_magnet_metadata_local_seed_torrent_selection_pause_restart_and_hash");
            await scenario.Item2();
            await File.WriteAllTextAsync(report,JsonSerializer.Serialize(new{passed=true,build=typeof(ReleaseSoak).Assembly.GetName().Version!.ToString(),scenario="R04",variant="owned-local-seed-magnet-and-torrent",root,scope="Actual MonoTorrent TCP seed, magnet metadata child, selected2MiB payload transfer/pause/service reopen/resume/SHA and excluded512KiB file. HTTPS torrent metadata is an injected deterministic handler; no external tracker/public availability or native UI claim. One selected existing scenario, no historical full suite."},new JsonSerializerOptions{WriteIndented=true}));
        }catch(Exception error){await File.WriteAllTextAsync(report,JsonSerializer.Serialize(new{passed=false,build=typeof(ReleaseSoak).Assembly.GetName().Version!.ToString(),error=error.ToString()}));throw;}
    }
    public static async Task Prepare(string profilePath,string media,string report){
        const string address="https://download.blender.org/peach/trailer/trailer_1080p.mov";
        await using var profile=new SqliteProfile(profilePath);
        await using var downloads=await DownloadManager.OpenAsync(profile);
        T Ok<T>(Result<T> result)=>result.Success?result.Value!:throw new IOException(result.Error!.Code+": "+result.Error.Message);
        Ok(await downloads.LimitsAsync(new(1,64,128),default));
        var root=await downloads.RegisterRootAsync(media);
        var draft=Ok(await downloads.PrepareAsync(new(Address:address),default));
        var plan=Ok(await downloads.PlanAsync(draft.Id,draft.Files.Select(f=>f.Id).ToArray(),root.Root,default));
        if(plan.Blockers.Count!=0)throw new IOException(string.Join(";",plan.Blockers));
        var job=Ok(await downloads.EnqueueAsync(new(Guid.NewGuid(),""),plan.Id,plan.Digest,default));
        async Task<DownloadEntry> Entry()=>Ok(await downloads.ListAsync(default)).Single(e=>e.Job.Id==job.Id);
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(90));
        DownloadEntry current;
        do {await Task.Delay(250,deadline.Token);current=await Entry();if(current.Job.Error!=null)throw new IOException(JsonSerializer.Serialize(current.Job.Error));}while(current.Job.Received<65536);
        Ok(await downloads.ControlAsync(new(Guid.NewGuid(),current.Job.Version),job.Id,"pause",default));
        do{await Task.Delay(100,deadline.Token);current=await Entry();}while(current.Job.State!=JobState.Paused);
        await File.WriteAllTextAsync(report,JsonSerializer.Serialize(new{prepared=true,job=current,expectedSha256="67A3ABDFD142E6C32A1994960077A5669B59A5745ADCEAC41DE8DE540736DC9F",address,scope="Preparation only. Native host resume, sustained playback and final independent readback required."},new JsonSerializerOptions{WriteIndented=true}));
    }
}
