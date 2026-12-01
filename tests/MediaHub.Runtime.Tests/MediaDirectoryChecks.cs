using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
using MediaHub.Hosting;
using MediaHub.Infrastructure;
using MediaHub.Infrastructure.Downloads;
static partial class DownloadChecks {
    public static IEnumerable<(string,Func<Task>)> MediaDirectoryChecks(string temp){
        yield return ("media_directory_lists_real_folders_and_filters_video_files",async()=>{
            var path=Path.Combine(temp,"media-physical");await using var db=new SqliteProfile(Path.Combine(path,"profile"));await using var downloads=await DownloadManager.OpenAsync(db,new DownloadHttp(new HttpFixture([1])));var media=Path.Combine(path,"app","Media");var directory=new MediaDirectory(media,downloads);
            var empty=await directory.ReadAsync(null,default);Assert(empty.Success&&empty.Value!.Folders.Count==0&&empty.Value.Files.Count==0);
            var folder=Path.Combine(media,"Личные съёмки");Directory.CreateDirectory(folder);Directory.CreateDirectory(Path.Combine(folder,"2026"));
            await File.WriteAllBytesAsync(Path.Combine(folder,"2026","Семья.MKV"),[1,2,3]);await File.WriteAllTextAsync(Path.Combine(folder,"notes.txt"),"not video");await File.WriteAllBytesAsync(Path.Combine(media,"root.mp4"),[4]);
            var stage=Path.Combine(media,".mediahub-owned.partial");Directory.CreateDirectory(stage);await File.WriteAllBytesAsync(Path.Combine(stage,"unfinished.mp4"),[9]);
            var all=(await directory.ReadAsync(null,default)).Value!;Assert(all.Folders.Select(f=>f.Name).SequenceEqual(["Личные съёмки"])&&all.Files.Count==2&&!all.Files.Any(f=>f.RelativeName.Contains("partial")));
            var selected=(await directory.ReadAsync("Личные съёмки",default)).Value!;Assert(selected.Files.Count==1&&selected.Files[0].Bytes==3&&selected.Files[0].RelativeName.EndsWith("Семья.MKV"));
            Directory.Move(folder,Path.Combine(media,"Архив"));Assert((await directory.ReadAsync("Личные съёмки",default)).Error?.Code=="not-found");Assert((await directory.ReadAsync(null,default)).Value!.Folders.Single().Name=="Архив");
        });
        yield return ("media_folder_creation_is_idempotent_and_rejects_escape_and_internal_names",async()=>{
            var path=Path.Combine(temp,"media-names");await using var db=new SqliteProfile(Path.Combine(path,"profile"));await using var downloads=await DownloadManager.OpenAsync(db,new DownloadHttp(new HttpFixture([1])));var media=Path.Combine(path,"app","Media");var directory=new MediaDirectory(media,downloads);
            foreach(var name in new[]{""," ","../escape","a/b","a\\b","C:\\bad",".mediahub-private","CON","bad.","bad ","a:ads"})Assert(!(await directory.CreateFolderAsync(name,default)).Success,name);
            Assert((await directory.CreateFolderAsync("Архив семьи",default)).Success);await File.WriteAllTextAsync(Path.Combine(media,"Архив семьи","preserve.txt"),"keep");Assert((await directory.CreateFolderAsync("Архив семьи",default)).Success);Assert(await File.ReadAllTextAsync(Path.Combine(media,"Архив семьи","preserve.txt"))=="keep");
            Assert((await directory.DownloadTargetAsync("../escape",default)).Error?.Code=="invalid-name");Assert(!Directory.Exists(Path.Combine(path,"app","escape")));
        });
        yield return ("completed_download_uses_media_subfolder_and_appears_in_directory",async()=>{
            var path=Path.Combine(temp,"media-transfer");await using var db=new SqliteProfile(Path.Combine(path,"profile"));await using var downloads=await DownloadManager.OpenAsync(db,new DownloadHttp(new HttpFixture([1,2,3])));var media=Path.Combine(path,"app","Media");var directory=new MediaDirectory(media,downloads);
            Assert((await directory.CreateFolderAsync("Свои видео",default)).Success);var target=(await directory.DownloadTargetAsync("Свои видео",default)).Value!;Assert(target.DisplayName==Path.Combine(media,"Свои видео"));
            var job=await Enqueue(downloads,target,"https://fixture.invalid/owned.mp4");await Until(async()=>(await Entry(downloads,job.Id)).Job.State==JobState.Completed);
            var scan=(await directory.ReadAsync("Свои видео",default)).Value!;Assert(scan.Files.Count==1&&scan.Files[0].Bytes==3&&scan.Files[0].RelativeName.EndsWith("owned.mp4"));Assert((await directory.DownloadTargetAsync(null,default)).Value!.DisplayName==media);
        });
        yield return ("cancelled_media_requests_do_not_create_a_directory",async()=>{
            var path=Path.Combine(temp,"media-cancel");await using var db=new SqliteProfile(Path.Combine(path,"profile"));await using var downloads=await DownloadManager.OpenAsync(db,new DownloadHttp(new HttpFixture([1])));var media=Path.Combine(path,"app","Media");var directory=new MediaDirectory(media,downloads);using var stop=new CancellationTokenSource();stop.Cancel();
            Assert((await directory.ReadAsync(null,stop.Token)).Error?.Code=="cancelled");Assert((await directory.CreateFolderAsync("No",stop.Token)).Error?.Code=="cancelled");Assert((await directory.DownloadTargetAsync(null,stop.Token)).Error?.Code=="cancelled");Assert(!Directory.Exists(media));
        });
        yield return ("media_scan_has_explicit_folder_and_file_budgets",async()=>{
            var path=Path.Combine(temp,"media-budget");await using var db=new SqliteProfile(Path.Combine(path,"profile"));await using var downloads=await DownloadManager.OpenAsync(db,new DownloadHttp(new HttpFixture([1])));var media=Path.Combine(path,"app","Media");var directory=new MediaDirectory(media,downloads);
            for(int i=0;i<201;i++)Directory.CreateDirectory(Path.Combine(media,"Folder"+i));for(int i=0;i<501;i++)await File.WriteAllBytesAsync(Path.Combine(media,"clip"+i+".mp4"),[1]);
            var scan=(await directory.ReadAsync(null,default)).Value!;Assert(scan.Truncated&&scan.Folders.Count==200&&scan.Files.Count==500);
        });
        yield return ("media_broker_requires_separate_rights_and_rejects_old_generation",async()=>{
            var path=Path.Combine(temp,"media-scope");await using var db=new SqliteProfile(Path.Combine(path,"profile"));await using var downloads=await DownloadManager.OpenAsync(db,new DownloadHttp(new HttpFixture([1])));var directory=new MediaDirectory(Path.Combine(path,"Media"),downloads);
            using var registry=new ExtensionRegistry(db.ForExtension,grantFactory:_=>[new(Right.LibraryRead,"media")]);registry.Register(new ExtensionManifest{Id="test.media",Name="Test",Version="2026.4.9.23",Assembly="unused.dll",EntryType="Unused"},new Fixture("test.media"));await registry.StartAsync();
            var service=new ScopedMediaDirectory(registry.Scope("test.media"),directory);Assert((await service.ReadAsync(null,default)).Success);Assert((await service.CreateFolderAsync("No",default)).Error?.Code=="permission-denied");Assert((await service.DownloadTargetAsync(null,default)).Error?.Code=="permission-denied");await registry.SetEnabledAsync("test.media",false);Assert(!(await service.ReadAsync(null,default)).Success);await registry.StopAllAsync();
        });
    }
}
