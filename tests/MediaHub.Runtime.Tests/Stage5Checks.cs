using System.Diagnostics;
using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
using MediaHub.Hosting;
using MediaHub.Infrastructure;
using MediaHub.Infrastructure.Downloads;
static partial class DownloadChecks {
    internal static readonly byte[] CoverPng=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAIAAAADCAIAAAA2iEnWAAAAFElEQVR4nGPUcItiYGBgYgADKAUADvoAzpHlY/cAAAAASUVORK5CYII=");
    sealed class LibraryFixture : IAsyncDisposable {
        public readonly string Path,Media;public readonly SqliteProfile Profile;public readonly DownloadManager Downloads;public readonly MediaDirectory Directory;public readonly LocalMediaImport Imports;public VideoLibrary Library;
        public LibraryFixture(string path,SqliteProfile profile,DownloadManager downloads,MediaDirectory directory,LocalMediaImport imports,VideoLibrary library){Path=path;Profile=profile;Downloads=downloads;Directory=directory;Imports=imports;Library=library;Media=directory.RootPath;}
        public static async Task<LibraryFixture> Open(string path){System.IO.Directory.CreateDirectory(path);var profile=new SqliteProfile(System.IO.Path.Combine(path,"profile"));var downloads=await DownloadManager.OpenAsync(profile,new DownloadHttp(new HttpFixture([1,2,3])));var media=new MediaDirectory(System.IO.Path.Combine(path,"app","Media"),downloads);await media.ReadAsync(null,default);var imports=new LocalMediaImport(media,profile);var library=await VideoLibrary.OpenAsync(profile,media,downloads,imports);return new(path,profile,downloads,media,imports,library);}
        public async Task<LibraryVideo[]> Scan(bool verify=false){var result=await Library.RefreshAsync(verify,default);Assert(result.Success,result.Error?.Message??"");return (await Library.ReadAsync(default)).Value!.Videos.ToArray();}
        public async Task Reopen(){await Library.DisposeAsync();Library=await VideoLibrary.OpenAsync(Profile,Directory,Downloads,Imports);}
        public async ValueTask DisposeAsync(){await Library.DisposeAsync();await Downloads.DisposeAsync();await Profile.DisposeAsync();}
    }
    static async Task WithLibrary(string temp,string name,Func<LibraryFixture,Task> test){await using var fixture=await LibraryFixture.Open(System.IO.Path.Combine(temp,name));await test(fixture);}
    static async Task<string> VideoFile(string root,string relative,byte[]? bytes=null){var path=System.IO.Path.GetFullPath(System.IO.Path.Combine(root,relative));System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);await File.WriteAllBytesAsync(path,bytes??[1,2,3]);return path;}
    public static IEnumerable<(string,Func<Task>)> Stage5(string temp){
        yield return ("schema2_upgrade_preserves_settings_queue_and_creates_library_backup",async()=>{
            var path=System.IO.Path.Combine(temp,"library-upgrade");await using(var legacy=new SqliteProfile(path,SqliteProfile.Migrations.Take(2).ToArray())){await legacy.WriteAsync("host","before","123");await legacy.WriteDownloadsAsync("{}");}
            await using var current=new SqliteProfile(path);Assert(SqliteProfile.SchemaVersion==3&&await current.ReadAsync("host","before")=="123"&&await current.ReadDownloadsAsync()=="{}"&&await current.ReadLibraryAsync()==null);Assert(System.IO.Directory.GetFiles(System.IO.Path.Combine(path,"backups"),"before-migration-v2-*.db").Length==1);
        });
        yield return ("filename_metadata_recognizes_seasons_episodes_years_and_quality_suffixes",()=>{
            foreach(var (file,title,season,episode,year) in new[]{("Show_S02E03_1080p.mkv","Show",(int?)2,(int?)3,(int?)null),("Show.1x02.mkv","Show",1,2,null),("Show - 07.mkv","Show",1,7,null),("Movie.2024.1080p.WEB-DL.mp4","Movie",null,null,2024)}){var value=VideoLibrary.Guess(System.IO.Path.Combine(temp,"Series",file),"Series");Assert(value.Title==title&&value.Season==season&&value.Episode==episode&&value.Year==year,file+" => "+value);}
            var nested=VideoLibrary.Guess(System.IO.Path.Combine(temp,"Сериал","Сезон 03","02.mkv"),"Сериал");Assert(nested.Title=="Сериал"&&nested.Season==3&&nested.Episode==2);return Task.CompletedTask;
        });
        yield return ("catalog_uuid_manual_metadata_and_cover_survive_reopen_and_external_rename",()=>WithLibrary(temp,"library-persist",async f=>{
            var file=await VideoFile(f.Media,"Series/Show.S01E01.mkv");await VideoFile(f.Media,"Series/Show.S01E02.mkv",[4,5,6]);await File.WriteAllBytesAsync(System.IO.Path.Combine(f.Media,"Series","cover.png"),CoverPng);
            var rows=await f.Scan();Assert(rows.Length==2&&rows.All(r=>r.Metadata.Title=="Show"&&r.Metadata.Season==1&&r.Metadata.CoverKey.Length==64));var one=rows.Single(r=>r.Metadata.Episode==1);var edited=await f.Library.UpdateAsync(one.Id,one.Version,new("Мой сериал",2,10,2026,"Личное описание",one.Metadata.CoverKey),false,default);Assert(edited.Success);Assert((await f.Library.UpdateAsync(one.Id,one.Version,new("Stale"),false,default)).Error?.Code=="conflict");
            var renamed=System.IO.Path.Combine(f.Media,"Series","renamed.mkv");File.Move(file,renamed);rows=await f.Scan(true);one=rows.Single(r=>r.Id==one.Id);Assert(one.DisplayPath==renamed&&one.Metadata.Title=="Мой сериал"&&one.Manual&&one.Metadata.Description=="Личное описание");await f.Reopen();one=(await f.Library.ReadAsync(default)).Value!.Videos.Single(r=>r.Id==one.Id);Assert(one.Metadata.Episode==10&&(await f.Library.CoverAsync(one.Metadata.CoverKey,default)).Value!.SequenceEqual(CoverPng));
        }));
        yield return ("catalog_detects_duplicates_missing_and_hash_checked_relink_without_data_loss",()=>WithLibrary(temp,"library-missing",async f=>{
            var source=await VideoFile(f.Media,"A/clip.mkv");await VideoFile(f.Media,"B/copy.mkv");var rows=await f.Scan();Assert(rows.Length==2&&rows.All(r=>r.Copies==2));var one=rows.Single(r=>r.DisplayPath==source);File.Delete(source);rows=await f.Scan();Assert(rows.Single(r=>r.Id==one.Id).Availability=="missing");
            var wrong=await VideoFile(f.Path,"outside/wrong.mkv",[9]);var bad=(await f.Imports.SelectLibraryFileAsync(wrong,default)).Value!;one=rows.Single(r=>r.Id==one.Id);Assert((await f.Library.RelinkAsync(one.Id,one.Version,bad.Id,default)).Error?.Code=="different-content");
            var replacement=await VideoFile(f.Path,"outside/relocated.mkv");var cap=(await f.Imports.SelectLibraryFileAsync(replacement,default)).Value!;var linked=await f.Library.RelinkAsync(one.Id,one.Version,cap.Id,default);Assert(linked.Success&&linked.Value!.Id==one.Id&&File.Exists(replacement));rows=await f.Scan();Assert(rows.Single(r=>r.Id==one.Id).DisplayPath==replacement&&rows.All(r=>r.Copies==2));
        }));
        yield return ("explicit_catalog_verification_detects_same_size_same_timestamp_replacement",()=>WithLibrary(temp,"library-verify",async f=>{
            var path=await VideoFile(f.Media,"clip.mkv");var row=(await f.Scan()).Single();var time=File.GetLastWriteTimeUtc(path);await File.WriteAllBytesAsync(path,[7,8,9]);File.SetLastWriteTimeUtc(path,time);var verified=(await f.Scan(true)).Single();Assert(verified.Sha256!=row.Sha256&&verified.Id==row.Id&&verified.Version!=row.Version);
        }));
        yield return ("import_copies_matching_subtitles_artwork_and_recovers_owned_staging",()=>WithLibrary(temp,"library-companions",async f=>{
            var video=await VideoFile(f.Path,"source/Show.S01E01.mkv");await File.WriteAllTextAsync(System.IO.Path.ChangeExtension(video,".ru.srt"),"1\n00:00:00,000 --> 00:00:01,000\nТекст");await File.WriteAllBytesAsync(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(video)!,"cover.png"),CoverPng);await File.WriteAllTextAsync(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(video)!,"unrelated.txt"),"keep");
            var plan=await ImportFilePlan(f.Imports,System.IO.Path.GetDirectoryName(video)!,"Show");Assert(plan.Files.Count==3);var done=await f.Imports.CommitAsync(plan.Id,plan.Digest,default);Assert(done.Success);Assert(File.Exists(System.IO.Path.Combine(plan.Destination,"Show.S01E01.ru.srt"))&&File.Exists(System.IO.Path.Combine(plan.Destination,"cover.png")));var row=(await f.Scan()).Single();Assert(row.Metadata.CoverKey.Length==64);
            var id=Guid.NewGuid();var stage=System.IO.Path.Combine(f.Media,".mediahub-import-"+id.ToString("N")+".partial");System.IO.Directory.CreateDirectory(stage);await File.WriteAllBytesAsync(System.IO.Path.Combine(stage,"partial.mkv"),[1]);await f.Profile.WriteOperationAsync(new(id,"import","copying",stage,System.IO.Path.Combine(f.Media,"Pending"),[new(video,"partial.mkv",row.Sha256,3)]));await f.Imports.RecoverAsync(default);Assert(!System.IO.Directory.Exists(stage)&&File.Exists(video)&&(await f.Profile.ReadOperationsAsync()).Single(o=>o.Id==id).State=="interrupted");
        }));
        yield return ("unrecognized_files_in_staging_are_preserved_for_review",()=>WithLibrary(temp,"library-unknown-stage",async f=>{
            var id=Guid.NewGuid();var stage=System.IO.Path.Combine(f.Media,".mediahub-import-"+id.ToString("N")+".partial");System.IO.Directory.CreateDirectory(stage);await File.WriteAllTextAsync(System.IO.Path.Combine(stage,"user.txt"),"keep");await f.Profile.WriteOperationAsync(new(id,"import","copying",stage,System.IO.Path.Combine(f.Media,"Pending"),[]));await f.Imports.RecoverAsync(default);Assert(File.Exists(System.IO.Path.Combine(stage,"user.txt"))&&(await f.Profile.ReadOperationsAsync()).Single().State=="needs-review");
        }));
        yield return ("completed_external_torrent_http_jobs_are_indexed_and_relocated_with_stable_identity",()=>WithLibrary(temp,"library-download",async f=>{
            var external=System.IO.Path.Combine(f.Path,"external");System.IO.Directory.CreateDirectory(external);var root=await f.Downloads.RegisterRootAsync(external);var job=await Enqueue(f.Downloads,root,"https://fixture.invalid/Show.S01E01.mkv");await Until(async()=>(await Entry(f.Downloads,job.Id)).Job.State==JobState.Completed);var original=(await f.Scan()).Single();Assert(!original.DisplayPath.StartsWith(f.Media)&&original.Metadata.Episode==1);
            var plan=(await f.Library.PreviewOrganizationAsync(original.Id,original.Version,"Show/Сезон 01/New.S01E01.mkv",default)).Value!;Assert(plan.Blockers.Count==0);var moved=await f.Library.CommitOrganizationAsync(plan.Id,plan.Digest,default);Assert(moved.Success);var rows=await f.Scan();Assert(rows.Length==1&&rows[0].Id==original.Id&&rows[0].DisplayPath.StartsWith(f.Media));Assert((await f.Downloads.ListAsync(default)).Value!.Single().Job.State==JobState.Completed);
        }));
        yield return ("organization_preview_conflicts_move_companions_and_restore_never_overwrite",()=>WithLibrary(temp,"library-move",async f=>{
            var file=await VideoFile(f.Media,"Old/Show.S01E01.mkv");await File.WriteAllTextAsync(System.IO.Path.ChangeExtension(file,".en.srt"),"subtitle");var row=(await f.Scan()).Single();var plan=(await f.Library.PreviewOrganizationAsync(row.Id,row.Version,"Show/Season 1/Renamed.mkv",default)).Value!;Assert(plan.Files.Count==2&&!File.Exists(plan.Files[0].Destination));Assert(!(await f.Library.CommitOrganizationAsync(plan.Id,"wrong",default)).Success);
            var result=await f.Library.CommitOrganizationAsync(plan.Id,plan.Digest,default);Assert(result.Success&&!File.Exists(file)&&File.Exists(plan.Files[0].Destination));var journal=(await f.Profile.ReadOperationsAsync()).Single();Assert(journal.Files.All(x=>File.Exists(x.Backup)));Assert((await f.Library.CommitOrganizationAsync(plan.Id,plan.Digest,default)).Success);Assert(!(await f.Library.CommitOrganizationAsync(plan.Id,"wrong",default)).Success);
            await File.WriteAllTextAsync(file,"new user data");Assert(!(await f.Library.ResumeAsync(plan.Id,true,default)).Success&&await File.ReadAllTextAsync(file)=="new user data");File.Delete(file);Assert((await f.Library.ResumeAsync(plan.Id,true,default)).Success);Assert(File.Exists(file)&&File.Exists(plan.Files[0].Destination)&&File.Exists(System.IO.Path.ChangeExtension(file,".en.srt")));Assert((await f.Scan()).Count(v=>v.Sha256==row.Sha256)==2);
        }));
        yield return ("organization_late_collision_and_cancel_leave_sources_intact_and_can_resume",()=>WithLibrary(temp,"library-move-interrupted",async f=>{
            var file=await VideoFile(f.Media,"Old/Show.S01E01.mkv");var row=(await f.Scan()).Single();var plan=(await f.Library.PreviewOrganizationAsync(row.Id,row.Version,"New/Show.S01E01.mkv",default)).Value!;using var stop=new CancellationTokenSource();f.Library.BeforeRetire=()=>{stop.Cancel();return Task.CompletedTask;};Assert(!(await f.Library.CommitOrganizationAsync(plan.Id,plan.Digest,stop.Token)).Success&&File.Exists(file)&&File.Exists(plan.Files[0].Destination));f.Library.BeforeRetire=null;
            await f.Scan();await f.Reopen();Assert((await f.Library.ResumeAsync(plan.Id,false,default)).Success);var rows=await f.Scan();Assert(rows.Length==1&&rows[0].Id==row.Id&&File.Exists(plan.Files[0].Destination));
        }));
        yield return ("organization_rejects_traversal_hidden_case_only_and_changed_sources",()=>WithLibrary(temp,"library-move-validation",async f=>{
            var file=await VideoFile(f.Media,"clip.mkv");var row=(await f.Scan()).Single();foreach(var target in new[]{"../escape.mkv",".hidden/new.mkv","CON.mkv","changed.mp4"})Assert(!(await f.Library.PreviewOrganizationAsync(row.Id,row.Version,target,default)).Success);var same=(await f.Library.PreviewOrganizationAsync(row.Id,row.Version,"CLIP.mkv",default)).Value!;Assert(same.Blockers.Count>0);
            await File.WriteAllBytesAsync(file,[9,8,7]);Assert((await f.Library.PreviewOrganizationAsync(row.Id,row.Version,"new.mkv",default)).Error?.Code=="stale-source");Assert(File.Exists(file)&&!File.Exists(System.IO.Path.Combine(f.Media,"new.mkv")));
        }));
        yield return ("catalog_permissions_keep_metadata_files_and_cover_access_separate",()=>WithLibrary(temp,"library-grants",async f=>{
            await VideoFile(f.Media,"clip.mkv");await f.Scan();using var registry=new ExtensionRegistry(grantFactory:_=>[new(Right.LibraryRead,"media")]);registry.Register(new ExtensionManifest{Id="test.library",Name="Test",Version="2026.4.9.23",Assembly="unused.dll",EntryType="Unused"},new Fixture("test.library"));await registry.StartAsync();var proxy=new ScopedVideoLibrary(registry.Scope("test.library"),f.Library);var row=(await proxy.ReadAsync(default)).Value!.Videos.Single();Assert((await proxy.UpdateAsync(row.Id,row.Version,new("No"),false,default)).Error?.Code=="permission-denied");Assert((await proxy.PreviewOrganizationAsync(row.Id,row.Version,"new.mkv",default)).Error?.Code=="permission-denied");Assert(!(await proxy.CoverAsync("../bad",default)).Success);await registry.SetEnabledAsync("test.library",false);Assert(!(await proxy.ReadAsync(default)).Success);await registry.StopAllAsync();
        }));
        foreach(var mode in new[]{"import-copy","import-published","move-published"}){
            var capture=mode;yield return ("real_process_crash_recovery_"+capture,()=>CrashStage5Async(System.IO.Path.Combine(temp,capture),capture));
        }
    }
    static async Task CrashStage5Async(string path,string mode){
        var executable=Environment.ProcessPath!;var start=new ProcessStartInfo(executable){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardOutput=true};if(System.IO.Path.GetFileNameWithoutExtension(executable).Equals("dotnet",StringComparison.OrdinalIgnoreCase))start.ArgumentList.Add(typeof(DownloadChecks).Assembly.Location);foreach(var arg in new[]{"--stage5-crash-child",path,mode})start.ArgumentList.Add(arg);
        using var child=Process.Start(start)!;await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));Assert(child.ExitCode==31,"Crash child: "+child.ExitCode+" "+await child.StandardError.ReadToEndAsync());
        await using var f=await LibraryFixture.Open(path);Assert(f.Profile.RecoveredUncleanShutdown);await f.Imports.RecoverAsync(default);var op=(await f.Profile.ReadOperationsAsync()).Single();
        if(mode=="import-copy"){Assert(!System.IO.Directory.Exists(op.Stage)&&File.Exists(op.Files[0].Source)&&op.State=="interrupted");}
        else if(mode=="import-published"){Assert(op.State=="completed"&&File.Exists(System.IO.Path.Combine(op.Destination,op.Files[0].Relative))&&File.Exists(op.Files[0].Source));Assert((await f.Imports.CommitAsync(op.Id,op.Message,default)).Success);}
        else{Assert(File.Exists(op.Files[0].Source)&&File.Exists(System.IO.Path.Combine(f.Media,op.Files[0].Relative)));Assert((await f.Library.ResumeAsync(op.Id,false,default)).Success);Assert(File.Exists(op.Files[0].Backup)&&!File.Exists(op.Files[0].Source));Assert((await f.Scan()).Single().Id==op.Video);}
    }
    internal static async Task Stage5CrashChildAsync(string path,string mode){
        var f=await LibraryFixture.Open(path);
        if(mode.StartsWith("import",StringComparison.Ordinal)){
            var source=await VideoFile(path,"source/Show.S01E01.mkv");var plan=await ImportFilePlan(f.Imports,source,"Crash");if(mode=="import-copy")f.Imports.BeforePublish=_=>{Environment.Exit(31);return Task.CompletedTask;};else f.Imports.AfterPublish=()=>{Environment.Exit(31);return Task.CompletedTask;};await f.Imports.CommitAsync(plan.Id,plan.Digest,default);
        }else{
            await VideoFile(f.Media,"Old/Show.S01E01.mkv");var row=(await f.Scan()).Single();var plan=(await f.Library.PreviewOrganizationAsync(row.Id,row.Version,"New/Show.S01E01.mkv",default)).Value!;f.Library.BeforeRetire=()=>{Environment.Exit(31);return Task.CompletedTask;};await f.Library.CommitOrganizationAsync(plan.Id,plan.Digest,default);
        }
        Environment.Exit(99);
    }
}
