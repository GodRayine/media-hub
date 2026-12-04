using System.Collections.Concurrent;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure;
using MediaHub.Infrastructure.Downloads;
namespace MediaHub.Android;

// SAF copies are temporary input, not a second media library. Successful
// commit removes only the owned staging directory; a relinked input is pinned.
sealed class MobileImportWorkspace(LocalMediaImport service,string profile):ILocalMediaImport {
    readonly string root=Path.Combine(profile,"mobile-import");
    readonly ConcurrentDictionary<Guid,string> sources=new(),plans=new();
    internal async ValueTask<Result<ImportSource>> Register(string path,CancellationToken ct){var result=await service.SelectAsync(path,ct);if(result.Success)sources[result.Value!.Id]=path;return result;}
    internal void Clean(string path){
        var target=Path.GetFullPath(path);var cache=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        if(!target.StartsWith(cache,StringComparison.Ordinal)||target==cache)throw new InvalidDataException("Invalid import cache cleanup");
        DownloadPaths.CheckLinks(target);if(Directory.Exists(target))Directory.Delete(target,true);else if(File.Exists(target))File.Delete(target);
    }
    internal async Task Recover(VideoLibrary library){
        if(!Directory.Exists(root))return;var snapshot=await library.ReadAsync(default);if(!snapshot.Success)return;
        foreach(var folder in Directory.EnumerateDirectories(root))if(Directory.GetCreationTimeUtc(folder)<DateTime.UtcNow.AddDays(-1)&&!snapshot.Value!.Videos.Any(v=>v.DisplayPath.StartsWith(folder+Path.DirectorySeparatorChar,StringComparison.Ordinal)))Clean(folder);
    }
    public async ValueTask<Result<ImportPlan>> PreviewAsync(Guid source,string? folder,string name,CancellationToken ct){var result=await service.PreviewAsync(source,folder,name,ct);if(result.Success&&sources.TryGetValue(source,out var path))plans[result.Value!.Id]=path;return result;}
    public async ValueTask<Result<ImportReceipt>> CommitAsync(Guid plan,string digest,CancellationToken ct){var result=await service.CommitAsync(plan,digest,ct);if(result.Success&&plans.TryRemove(plan,out var path)){var folder=Directory.Exists(path)?Directory.GetParent(path)!.FullName:Path.GetDirectoryName(path)!;try{Clean(folder);}catch(IOException){}catch(UnauthorizedAccessException){}}return result;}
    public ValueTask<Result<ImportProgress>> ProgressAsync(Guid plan,CancellationToken ct)=>service.ProgressAsync(plan,ct);
}
