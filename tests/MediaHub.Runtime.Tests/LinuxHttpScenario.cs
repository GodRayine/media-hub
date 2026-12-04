using System.Security.Cryptography;
using System.Text.Json;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure;
using MediaHub.Infrastructure.Downloads;

static class LinuxHttpScenario {
    const string Address="https://download.blender.org/peach/trailer/trailer_1080p.mov";
    const string Expected="67A3ABDFD142E6C32A1994960077A5669B59A5745ADCEAC41DE8DE540736DC9F";
    public static async Task Run(string path,string phase){
        if(!OperatingSystem.IsLinux())throw new PlatformNotSupportedException();
        Directory.CreateDirectory(path);
        await using var db=new SqliteProfile(Path.Combine(path,"profile"));
        await using var service=await DownloadManager.OpenAsync(db);
        service.TransferFailed+=e=>Console.Error.WriteLine(e);
        async Task<DownloadEntry> Entry(Guid id)=>(await service.ListAsync(default)).Value!.Single(e=>e.Job.Id==id);
        async Task Until(Func<Task<bool>> condition){using var deadline=new CancellationTokenSource(TimeSpan.FromMinutes(3));while(!await condition())await Task.Delay(150,deadline.Token);}
        if(phase=="prepare"){
            Require((await service.LimitsAsync(new(1,512,128),default)).Success,"limits");
            var root=await service.RegisterRootAsync(path);
            var draft=await service.PrepareAsync(new(Address:Address),default);Require(draft.Success,"public HEAD");
            var plan=await service.PlanAsync(draft.Value!.Id,draft.Value.Files.Select(f=>f.Id).ToArray(),root.Root,default);Require(plan.Success&&plan.Value!.Blockers.Count==0,"plan");
            var job=await service.EnqueueAsync(new(Guid.NewGuid(),""),plan.Value!.Id,plan.Value.Digest,default);Require(job.Success,"enqueue");
            var id=job.Value!.Id;
            await Until(async()=>{var j=(await Entry(id)).Job;Require(j.Error==null,JsonSerializer.Serialize(j.Error));return j.Received>=262144&&j.Received<j.Total;});
            var current=(await Entry(id)).Job;Require((await service.ControlAsync(new(Guid.NewGuid(),current.Version),id,"pause",default)).Success,"pause");
            await Until(async()=>(await Entry(id)).Job.State==JobState.Paused);
            await File.WriteAllTextAsync(Path.Combine(path,"partial.json"),JsonSerializer.Serialize((await Entry(id)).Job));
            Console.WriteLine("Partial HTTP transfer paused; process may exit.");
        }else if(phase=="resume"){
            var old=JsonSerializer.Deserialize<Job>(await File.ReadAllTextAsync(Path.Combine(path,"partial.json")))!;
            var current=(await Entry(old.Id)).Job;Require(current.State==JobState.Paused&&current.Received==old.Received&&old.Received>0,"durable partial state");
            Require((await service.LimitsAsync(new(1,8192,128),default)).Success,"resume limits");
            Require((await service.ControlAsync(new(Guid.NewGuid(),current.Version),current.Id,"resume",default)).Success,"resume");
            await Until(async()=>{var j=(await Entry(old.Id)).Job;Require(j.Error==null,JsonSerializer.Serialize(j.Error));return j.State==JobState.Completed;});
            var completed=await Entry(old.Id);var file=Path.Combine(completed.Destination,completed.Files.Single().Name);
            var hash=Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(file)));Require(hash==Expected,"independent official source SHA256");
            await File.WriteAllTextAsync(Path.Combine(path,"result.json"),JsonSerializer.Serialize(new{passed=true,scenario="L04",variant="technical-http",address=Address,pausedBytes=old.Received,completedBytes=completed.Job.Received,sha256=hash,processReopened=true,backend="Default production DownloadManager/DownloadHttp; no injected transport"}));
        }else throw new ArgumentException("phase");
    }
    static void Require(bool ok,string criterion){if(!ok)throw new Exception("L04 HTTP: "+criterion);}
}
