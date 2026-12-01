using MediaHub.Infrastructure;
static partial class DownloadChecks {
    public static IEnumerable<(string,Func<Task>)> Stage6(string temp){
        yield return ("next_episode_orders_seasons_skips_missing_duplicates_and_other_series_groups",()=>WithLibrary(temp,"playback-next",async f=>{
            await VideoFile(f.Media,"Series/Show.S01E02.mkv",[1]);await VideoFile(f.Media,"Series/Show.S01E10.mkv",[2]);await VideoFile(f.Media,"Series/Show.S02E01.mkv",[3]);await VideoFile(f.Media,"Other/Show.S01E03.mkv",[4]);await VideoFile(f.Media,"Series/Different.S01E03.mkv",[5]);
            var rows=await f.Scan();var first=rows.Single(r=>r.FileName=="Show.S01E02.mkv");var next=await f.Library.NextPlaybackAsync(first.Id,default);Assert(next?.FileName=="Show.S01E10.mkv");
            File.Delete(next!.DisplayPath);await f.Scan();Assert((await f.Library.NextPlaybackAsync(first.Id,default))?.FileName=="Show.S02E01.mkv");Assert(await f.Library.NextPlaybackAsync(rows.Single(r=>r.FileName=="Show.S02E01.mkv").Id,default)==null);
        }));
        yield return ("watched_progress_is_visible_in_catalog_and_invalidated_by_content_change",()=>WithLibrary(temp,"playback-progress",async f=>{
            var path=await VideoFile(f.Media,"Show.S01E01.mkv");var row=(await f.Scan()).Single();var store=new PlaybackBookmarks(f.Profile);await store.SaveAsync(row.Id,new(row.Sha256,9000,10000,true));
            Assert((await f.Library.ReadAsync(default)).Value!.Videos.Single().Progress is {Watched:true,PositionMs:9000});await f.Reopen();Assert((await f.Library.ReadAsync(default)).Value!.Videos.Single().Progress!.Watched);
            await File.WriteAllBytesAsync(path,[7,8,9]);await f.Scan(true);Assert((await f.Library.ReadAsync(default)).Value!.Videos.Single().Progress==null);
        }));
        yield return ("external_subtitles_are_validated_copied_to_profile_and_do_not_mutate_source",()=>WithLibrary(temp,"playback-subtitles",async f=>{
            var path=System.IO.Path.Combine(f.Path,"example.ru.srt");var text="1\n00:00:00,000 --> 00:00:03,000\nКириллица";await File.WriteAllTextAsync(path,text);
            var result=await f.Library.PrepareSubtitleAsync(path,default);Assert(result.Success&&result.Value!=path&&File.Exists(result.Value)&&await File.ReadAllTextAsync(result.Value!)==text&&await File.ReadAllTextAsync(path)==text);
            Assert((await f.Library.PrepareSubtitleAsync(path,default)).Value==result.Value);Assert(!(await f.Library.PrepareSubtitleAsync(System.IO.Path.Combine(f.Path,"missing.srt"),default)).Success);
            var wrong=System.IO.Path.Combine(f.Path,"data.exe");await File.WriteAllTextAsync(wrong,text);Assert(!(await f.Library.PrepareSubtitleAsync(wrong,default)).Success);
            using(var large=File.Create(System.IO.Path.Combine(f.Path,"large.srt")))large.SetLength(10485761);Assert(!(await f.Library.PrepareSubtitleAsync(System.IO.Path.Combine(f.Path,"large.srt"),default)).Success);
        }));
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
