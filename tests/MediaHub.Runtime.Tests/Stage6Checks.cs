using MediaHub.Infrastructure;
static partial class DownloadChecks {
    public static IEnumerable<(string,Func<Task>)> Stage6(string temp){
        yield return ("playback_resolves_only_available_catalog_identity_and_matching_content",()=>WithLibrary(temp,"playback-resolver",async f=>{
            var path=await VideoFile(f.Media,"Series/S01E01.mkv");var row=(await f.Scan()).Single();
            var asset=await f.Library.ResolvePlaybackAsync(row.Id,default);Assert(asset.Success&&asset.Value!.Path==path&&asset.Value.Hash==row.Sha256);
            Assert(!(await f.Library.ResolvePlaybackAsync(Guid.NewGuid(),default)).Success);
            await File.WriteAllBytesAsync(path,[7,8,9]);Assert((await f.Library.ResolvePlaybackAsync(row.Id,default)).Error?.Code=="changed-file");
            File.Delete(path);Assert(!(await f.Library.ResolvePlaybackAsync(row.Id,default)).Success);
        }));
        yield return ("playback_bookmarks_survive_profile_reopen_and_never_follow_other_content",async()=>{
            var path=System.IO.Path.Combine(temp,"playback-bookmarks");var id=Guid.NewGuid();var hash=new string('A',64);
            await using(var profile=new SqliteProfile(path)){var store=new PlaybackBookmarks(profile);await store.SaveAsync(id,new(hash,42000,100000,false));Assert(await store.ReadAsync(id,new string('B',64),default)==null);}
            await using(var profile=new SqliteProfile(path)){var store=new PlaybackBookmarks(profile);var saved=await store.ReadAsync(id,hash,default);Assert(saved is {PositionMs:42000,Completed:false});await store.SaveAsync(id,new(hash,100000,100000,true));Assert((await store.ReadAsync(id,hash,default))!.Completed);}
        });
        yield return ("playback_bookmarks_reject_negative_and_out_of_duration_positions",async()=>{
            await using var profile=new SqliteProfile(System.IO.Path.Combine(temp,"playback-invalid"));var store=new PlaybackBookmarks(profile);var id=Guid.NewGuid();
            foreach(var value in new[]{new PlaybackBookmark("x",0,10,false),new(new string('A',64),-1,10,false),new(new string('A',64),11,10,false)}){
                bool rejected=false;try{await store.SaveAsync(id,value);}catch(ArgumentException){rejected=true;}Assert(rejected);
            }
            Assert(await store.ReadAsync(id,new string('A',64),default)==null);
            await profile.WriteAsync("playback",id.ToString("N"),"[1,2]");Assert(await store.ReadAsync(id,new string('A',64),default)==null);
        });
    }
}
