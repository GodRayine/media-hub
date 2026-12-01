using System.Security.Cryptography;
using System.Text.Json;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure;
using MediaHub.Infrastructure.Downloads;
using MediaHub.Infrastructure.Sources;
static partial class DownloadChecks {
    public static async Task LiveAsync(string root){
        var path=Path.Combine(root,"validation/stage4/live-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(path);
        await using var db=new SqliteProfile(Path.Combine(path,"profile"));await using var service=await DownloadManager.OpenAsync(db);service.TransferFailed+=e=>Console.Error.WriteLine(e);
        using var source=new AniLibertySource();var release=await source.GetReleaseAsync(new("aniliberty","10323",""),default);Assert(release.Success,release.Error?.Message??"");
        var prepared=await service.PrepareAsync(new(release.Value!.Release,release.Value.Options.First().Id),default);Assert(prepared.Success,JsonSerializer.Serialize(prepared.Error));
        var target=await service.RegisterRootAsync(path);var job=await Enqueue(service,target,"https://raw.githubusercontent.com/alanmcgovern/monotorrent/e78faebd0aec117146cffccaaea987ab0629eec0/LICENSE");
        await Until(async()=>{var current=(await Entry(service,job.Id)).Job;if(current.Error!=null)throw new IOException(JsonSerializer.Serialize(current.Error));return current.State==JobState.Completed;},40);
        var downloaded=Path.Combine((await Entry(service,job.Id)).Destination,"LICENSE");var expected=Path.Combine(root,"dev-tools/downloads/stage4/monotorrent-src/LICENSE");var actualHash=SHA256.HashData(await File.ReadAllBytesAsync(downloaded));var expectedHash=SHA256.HashData(await File.ReadAllBytesAsync(expected));Assert(actualHash.SequenceEqual(expectedHash));
        var report=new{passed=true,version=typeof(DownloadManager).Assembly.GetName().Version!.ToString(),sourceRelease=release.Value.Release.ExternalId,realTorrentFiles=prepared.Value!.Files.Count,realHttpVerifiedSha256=Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(downloaded))),scope="Public AniLiberty metainfo only; completed HTTPS download of pinned MIT license. No remote video payload downloaded.",profile=path};
        await File.WriteAllTextAsync(Path.Combine(root,"validation/stage4-download-live.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));Console.WriteLine(JsonSerializer.Serialize(report));
    }
}
