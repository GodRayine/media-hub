using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure;
using MediaHub.Infrastructure.Downloads;
using MonoTorrent;
using MonoTorrent.Client;

static class AndroidDesignFixScenario {
    public static async Task Run(string path){
        if(Directory.Exists(path))throw new InvalidOperationException("Use a fresh scenario directory");
        Directory.CreateDirectory(path);int assertions=0;
        void Check(bool value,string why){assertions++;if(!value)throw new InvalidOperationException(why);}
        var source=Path.Combine(path,"owned.bin");var payload=RandomNumberGenerator.GetBytes(32768);await File.WriteAllBytesAsync(source,payload);
        var metainfo=Path.Combine(path,"owned.torrent");await new TorrentCreator(TorrentType.V1Only){PieceLength=16384}.CreateAsync(new TorrentFileSource(source){TorrentName="owned.bin"},metainfo);
        var bytes=await File.ReadAllBytesAsync(metainfo);var profilePath=Path.Combine(path,"profile");
        await using var profile=new SqliteProfile(profilePath);var transport=new InterruptedMetadata(bytes);
        await using var manager=await DownloadManager.OpenAsync(profile,new DownloadHttp(transport),startSuspended:true);
        var stages=new List<string>();manager.TransferFailed+=e=>stages.Add((string?)e.Data["download.preparation"]??"");
        var cache=Path.Combine(profilePath,"downloads","metainfo");Directory.CreateDirectory(Path.GetDirectoryName(cache)!);await File.WriteAllTextAsync(cache,"own storage collision");
        var address=new DownloadRequest(Address:"https://example.test/owned.torrent");
        var cut=await manager.PrepareAsync(address,default);
        Check(cut.Error?.Code=="network-read-failed","Network body IO must not be reported as a storage error");
        var blocked=await manager.PrepareAsync(address,default);
        Check(blocked.Error?.Code=="metadata-storage","Metadata storage failure has its own recovery message");
        File.Move(cache,cache+".blocked");
        var retry=await manager.PrepareAsync(address,default);
        Check(retry.Success&&retry.Value!.Files.Count==1&&retry.Value.Files[0].Bytes==payload.Length,"Retry returns actual torrent files");
        var media=Path.Combine(path,"Media");Directory.CreateDirectory(media);var root=await manager.RegisterRootAsync(media);
        var plan=await manager.PlanAsync(retry.Value!.Id,retry.Value.Files.Select(f=>f.Id).ToArray(),root.Root,default);
        Check(plan.Success&&plan.Value!.Blockers.Count==0&&plan.Value.Bytes==payload.Length,"Real metadata can produce a valid plan after recovery");
        Check((await manager.ListAsync(default)).Value!.Count==0,"Preparation never starts a download");
        Check(SHA256.HashData(await File.ReadAllBytesAsync(source)).SequenceEqual(SHA256.HashData(payload)),"Original payload unchanged");
        Check(stages.SequenceEqual(new[]{"metadata","cache"}),"Failure diagnostics retain safe preparation stages");
        var invalid=await manager.PrepareAsync(new(Address:"http://example.test/file"),default);
        Check(invalid.Error?.Code=="invalid-input"&&!DownloadHttp.Public(IPAddress.Loopback),"HTTPS and public endpoint guards retained");
        var result=new{scenario="A03",variant="technical-download-errors",passed=true,assertions,networkCode=cut.Error!.Code,storageCode=blocked.Error!.Code,files=retry.Value.Files.Select(f=>new{f.Name,f.Bytes}),planBytes=plan.Value!.Bytes,sourceSha256=Convert.ToHexString(SHA256.HashData(payload))};
        await File.WriteAllTextAsync(Path.Combine(path,"result.json"),JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true}));Console.WriteLine(JsonSerializer.Serialize(result));
    }
    sealed class InterruptedMetadata(byte[] metainfo):HttpMessageHandler {
        int requests;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct){
            HttpContent body=Interlocked.Increment(ref requests)==1?new BrokenContent():new ByteArrayContent(metainfo);
            body.Headers.ContentType=new MediaTypeHeaderValue("application/x-bittorrent");return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=body});
        }
    }
    sealed class BrokenContent:HttpContent {
        protected override Task SerializeToStreamAsync(Stream stream,System.Net.TransportContext? context)=>throw new IOException("Synthetic interrupted body");
        protected override Task<Stream> CreateContentReadStreamAsync()=>Task.FromResult<Stream>(new BrokenBody());
        protected override bool TryComputeLength(out long length){length=0;return false;}
    }
    sealed class BrokenBody:MemoryStream {public override ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken ct=default)=>ValueTask.FromException<int>(new IOException("Synthetic interrupted body"));}
}
