using System.Diagnostics;
using System.Security.Cryptography;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure;
using MediaHub.Infrastructure.Downloads;
static partial class DownloadChecks {
    static byte[] CrashPayload()=>Enumerable.Range(0,2*1024*1024).Select(i=>(byte)(i%251)).ToArray();
    public static async Task CrashChildAsync(string path){
        using var deadline=new Timer(_=>Environment.Exit(30),null,TimeSpan.FromSeconds(30),Timeout.InfiniteTimeSpan);
        await using var db=new SqliteProfile(Path.Combine(path,"profile"));await using var service=await DownloadManager.OpenAsync(db,new DownloadHttp(new HttpFixture(CrashPayload())));
        var root=await service.RegisterRootAsync(path);await service.LimitsAsync(new(1,128,128),default);var job=await Enqueue(service,root,"https://fixture.invalid/crash.bin");
        await Until(async()=>{var current=(await Entry(service,job.Id)).Job;return current.Received>0&&current.Received<current.Total&&current.State==JobState.Downloading;});
        await File.WriteAllTextAsync(Path.Combine(path,"ready"),job.Id.ToString());
        // Abrupt process termination deliberately skips Stop/Dispose/finally.
        Environment.Exit(29);
    }
    public static IEnumerable<(string,Func<Task>)> CrashChecks(string temp){
        yield return ("download_http_abrupt_process_exit_recovers_partial_range_and_hash",async()=>{
            var path=Path.Combine(temp,"download-crash");Directory.CreateDirectory(path);
            var info=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};
            if(Path.GetFileNameWithoutExtension(Environment.ProcessPath!).Equals("dotnet",StringComparison.OrdinalIgnoreCase))info.ArgumentList.Add(typeof(DownloadChecks).Assembly.Location);
            info.ArgumentList.Add("--download-crash-child");info.ArgumentList.Add(path);
            using(var child=Process.Start(info)!){await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(35));Assert(child.ExitCode==29,await child.StandardError.ReadToEndAsync());}
            var id=Guid.Parse(await File.ReadAllTextAsync(Path.Combine(path,"ready")));await using var db=new SqliteProfile(Path.Combine(path,"profile"));Assert(db.RecoveredUncleanShutdown);
            var payload=CrashPayload();var transport=new HttpFixture(payload);await using var service=await DownloadManager.OpenAsync(db,new DownloadHttp(transport));await service.LimitsAsync(new(1,512,128),default);
            await Until(async()=>(await Entry(service,id)).Job.State==JobState.Completed);var entry=await Entry(service,id);
            Assert(transport.Ranges.Any(r=>r>0));Assert(SHA256.HashData(await File.ReadAllBytesAsync(Path.Combine(entry.Destination,"crash.bin"))).SequenceEqual(SHA256.HashData(payload)));
        });
        yield return ("download_schema1_profile_upgrade_preserves_settings_and_backups",async()=>{
            var path=Path.Combine(temp,"download-upgrade");await using(var old=new SqliteProfile(path,SqliteProfile.Migrations.Take(1).ToArray()))await old.WriteAsync("host","existing","123");
            await using var current=new SqliteProfile(path);Assert(await current.ReadAsync("host","existing")=="123");Assert(Directory.EnumerateFiles(Path.Combine(path,"backups"),"before-migration-v1-*.db").Any());
            await using var service=await DownloadManager.OpenAsync(current,new DownloadHttp(new HttpFixture([1])));Assert((await service.ListAsync(default)).Value!.Count==0);
        });
    }
}
