using System.Security.Cryptography;
using System.Text.Json;
using MediaHub.Infrastructure;
using MediaHub.Infrastructure.Downloads;

static class LinuxPathScenario {
    public static async Task Run(string root){
        if(!OperatingSystem.IsLinux())throw new PlatformNotSupportedException();
        Directory.CreateDirectory(root);var source=Path.Combine(root,"source");Directory.CreateDirectory(source);
        var a=Path.Combine(source,"Case.mp4");var b=Path.Combine(source,"case.mp4");
        await File.WriteAllBytesAsync(a,[1,2,3]);await File.WriteAllBytesAsync(b,[7,8,9,10]);
        await using var profile=new SqliteProfile(Path.Combine(root,"profile"));
        await using var downloads=await DownloadManager.OpenAsync(profile);
        var media=new MediaDirectory(Path.Combine(root,"app","Media"),downloads);var import=new LocalMediaImport(media,profile);
        var selected=await import.SelectAsync(source,default);Require(selected.Success,"source");
        var preview=await import.PreviewAsync(selected.Value!.Id,null,"Мои видео",default);Require(preview.Success&&preview.Value!.Blockers.Count==0&&preview.Value.Files.Count==2,"case-sensitive preview");
        var commit=await import.CommitAsync(preview.Value!.Id,preview.Value.Digest,default);Require(commit.Success&&commit.Value!.Added==2,"copy");
        await using var library=await VideoLibrary.OpenAsync(profile,media,downloads,import);Require((await library.RefreshAsync(true,default)).Success,"scan");
        var snapshot=(await library.ReadAsync(default)).Value!;Require(snapshot.Videos.Count==2&&snapshot.Videos.Select(v=>v.Id).Distinct().Count()==2,"distinct UUIDs");
        foreach(var file in new[]{a,b}){
            var destination=Path.Combine(preview.Value.Destination,Path.GetFileName(file));
            var sourceHash=SHA256.HashData(await File.ReadAllBytesAsync(file));var copyHash=SHA256.HashData(await File.ReadAllBytesAsync(destination));
            Require(sourceHash.SequenceEqual(copyHash),"source/hash preserved");
        }
        var chosen=snapshot.Videos.Single(v=>v.FileName=="Case.mp4");
        var changed=await library.UpdateAsync(chosen.Id,chosen.Version,chosen.Metadata with{Title="Правка Case"},false,default);Require(changed.Success,"metadata update");
        Require(!(await library.SetWatchStateAsync(chosen.Id,chosen.Version,true,false,default)).Success,"stale revision denied");
        Require((await library.SetWatchStateAsync(chosen.Id,changed.Value!.Version,true,false,default)).Error?.Code=="unknown-duration","unknown duration denied");
        var plan=await library.PreviewOrganizationAsync(chosen.Id,changed.Value.Version,"Другая папка/Case.mp4",default);Require(plan.Success&&plan.Value!.Blockers.Count==0,"organization preview");
        Require((await library.CommitOrganizationAsync(plan.Value!.Id,plan.Value.Digest,default)).Success,"organization commit");
        var result=(await library.ReadAsync(default)).Value!;Require(result.Videos.Single(v=>v.FileName=="case.mp4").Metadata.Title!="Правка Case","neighbor metadata isolated");
        var outside=Path.Combine(root,"outside");Directory.CreateDirectory(outside);Directory.CreateSymbolicLink(Path.Combine(media.RootPath,"link"),outside);
        bool denied=false;try{DownloadPaths.Safe(media.RootPath,"link/escape.mp4");}catch(IOException){denied=true;}Require(denied&&!File.Exists(Path.Combine(outside,"escape.mp4")),"symlink denied");
        denied=false;try{DownloadPaths.Safe(media.RootPath,"../escape.mp4");}catch(InvalidDataException){denied=true;}Require(denied,"parent denied");
        File.WriteAllText(Path.Combine(root,"result.json"),JsonSerializer.Serialize(new{passed=true,scenario="L02",videos=2,distinctIds=true,sourceAndCopyHashes=true,metadataIsolation=true,organization=true,symlinkAndParentDenied=true}));
    }
    static void Require(bool ok,string criterion){if(!ok)throw new Exception("L02: "+criterion);}
}
