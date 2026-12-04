using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure.Downloads;
namespace MediaHub.Infrastructure;

public sealed partial class VideoLibrary : IVideoLibrary,IAsyncDisposable {
    internal sealed record Row(Guid Id,long Revision,string Path,string Root,string Group,string GroupName,long Bytes,long Modified,string Hash,string Availability,VideoMetadata Metadata,bool Manual,string[] Aliases,string Hint="");
    sealed record State(Row[] Rows,long PathEpoch=0);
    sealed record Location(string Path,string Root,string Group,string GroupName,string Hint="");
    readonly SqliteProfile profile;readonly MediaDirectory media;readonly DownloadManager downloads;readonly LocalMediaImport imports;
    readonly SemaphoreSlim gate=new(1,1),scanGate=new(1,1);readonly CancellationTokenSource stopping=new();
    string lastSavedJson="";State state=new([]);Task worker=Task.CompletedTask;volatile bool scanning;string status="";
    internal Func<string,bool>? ValidateCover;
    readonly Dictionary<string,(long Bytes,long Modified,string Hash)> hashCache=new(FileSystemPaths.Comparer);
    VideoLibrary(SqliteProfile profile,MediaDirectory media,DownloadManager downloads,LocalMediaImport imports){this.profile=profile;this.media=media;this.downloads=downloads;this.imports=imports;}
    public static async Task<VideoLibrary> OpenAsync(SqliteProfile profile,MediaDirectory media,DownloadManager downloads,LocalMediaImport imports){
        var library=new VideoLibrary(profile,media,downloads,imports);var json=await profile.ReadLibraryAsync();if(json!=null){library.lastSavedJson=json;library.state=JsonSerializer.Deserialize<State>(json)??throw new InvalidDataException("Invalid library");}
        if(library.state.Rows==null||library.state.Rows.Length>10000||library.state.Rows.Any(r=>r.Aliases==null||r.Aliases.Length>64||r.Metadata==null))throw new InvalidDataException("Library quota");return library;
    }
    internal void Start(){worker=Task.Run(async()=>{
        try{await imports.RecoverAsync(stopping.Token);await RecoverMovesAsync(stopping.Token);while(!stopping.IsCancellationRequested){await RefreshAsync(false,stopping.Token);await Task.Delay(3000,stopping.Token);}}
        catch(OperationCanceledException)when(stopping.IsCancellationRequested){}
        catch(Exception e)when(e is not OutOfMemoryException){status="Проверка каталога остановлена. Обновите список или откройте Диагностику.";await profile.RecordAsync("library.background-failed",e);}
    });}
    static bool Visible(string path)=>!Path.GetFileName(path).StartsWith('.')&&(File.GetAttributes(path)&(FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint))==0;
    internal static async Task<string> HashAsync(string path,CancellationToken ct){DownloadPaths.CheckLinks(path);await using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,1024*1024,FileOptions.Asynchronous|FileOptions.SequentialScan);return Convert.ToHexString(await SHA256.HashDataAsync(stream,ct));}
    static Result<T> Fail<T>(Exception e)=>e switch{
        OperationCanceledException=>Result<T>.Fail("cancelled","Действие отменено. Сохранённые данные не потеряны."),
        InvalidDataException or ArgumentException=>Result<T>.Fail("invalid-input","Проверьте значения полей и путь назначения."),
        _=>Result<T>.Fail("storage-unavailable","Не удалось выполнить действие. Проверьте доступ к файлам и повторите попытку.",true)
    };
    async Task SaveAsync(State next,CancellationToken ct=default){var json=JsonSerializer.Serialize(next);if(json!=lastSavedJson){await profile.WriteLibraryAsync(json,ct);lastSavedJson=json;}state=next;}
    static string Version(Row row)=>row.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture);
    static LibraryVideo Public(Row row,int copies)=>new(row.Id,Version(row),Path.GetFileName(row.Path),row.Path,row.Group,row.GroupName,row.Bytes,row.Hash,row.Availability,row.Metadata,row.Manual,copies){SuggestedRelativeName=Suggested(row)};
    public async ValueTask<Result<LibrarySnapshot>> ReadAsync(CancellationToken cancellation){
        try{
            Row[] rows;await gate.WaitAsync(cancellation);try{rows=state.Rows;}finally{gate.Release();}
            var groups=await Task.Run(()=>{
                var result=new List<LibraryGroup>();if(Directory.Exists(media.RootPath))foreach(var path in FolderPaths(media.RootPath,cancellation)){var relative=Path.GetRelativePath(media.RootPath,path).Replace(Path.DirectorySeparatorChar,'/');result.Add(new("media:"+relative,relative));}
                result.AddRange(rows.Where(r=>!r.Group.StartsWith("media:",StringComparison.Ordinal)).Select(r=>new LibraryGroup(r.Group,r.GroupName)));return result.DistinctBy(g=>g.Key).OrderBy(g=>g.Name,FileSystemPaths.Comparer).ToArray();
            },cancellation);
            var copies=rows.Where(r=>r.Availability=="available").GroupBy(r=>r.Hash).ToDictionary(g=>g.Key,g=>g.Count());
            var operations=(await profile.ReadOperationsAsync()).Where(o=>o.Kind=="move"||o.State is "interrupted" or "needs-review").TakeLast(100).Reverse().Select(OperationPublic).ToArray();
            var videos=new List<LibraryVideo>();var progress=await profile.ReadPlaybackAsync(cancellation);
            foreach(var row in rows){var bookmark=PlaybackBookmarks.Parse(progress.GetValueOrDefault(row.Hash)??progress.GetValueOrDefault(row.Id.ToString("N")),row.Hash);videos.Add(Public(row,copies.GetValueOrDefault(row.Hash)) with{Progress=bookmark==null?null:new(bookmark.PositionMs,bookmark.DurationMs,bookmark.Completed)});}
            return Result<LibrarySnapshot>.Ok(new(videos,groups,operations,scanning,status){MediaPath=media.RootPath});
        }catch(Exception e)when(e is not OutOfMemoryException){return Fail<LibrarySnapshot>(e);}
    }
    static FileOperation OperationPublic(DiskOperation o)=>new(o.Id,o.Kind,o.State,o.Message.Length>0&&o.Kind!="import"?o.Message:o.Kind=="import"?"Незавершённый импорт: исходники сохранены. Выберите источник заново.":"Операция с файлами",o.Kind=="move"&&o.State is "interrupted" or "published",o.Kind=="move"&&o.State is "completed" or "published" or "interrupted"){Name=o.Kind=="import"?Path.GetFileName(o.Destination):Path.GetFileName(o.Files.FirstOrDefault()?.Source??"Видео")};
    static IEnumerable<string> FolderPaths(string root,CancellationToken ct){
        int visited=0;var pending=new Stack<(string Path,int Depth)>();pending.Push((root,0));
        while(pending.TryPop(out var dir)){ct.ThrowIfCancellationRequested();DownloadPaths.CheckLinks(dir.Path);foreach(var path in Directory.EnumerateDirectories(dir.Path)){ct.ThrowIfCancellationRequested();if(!Visible(path))continue;DownloadPaths.CheckLinks(path);if(++visited>10000||dir.Depth>=64)throw new InvalidDataException("Folder quota");yield return path;pending.Push((path,dir.Depth+1));}}
    }
    static IEnumerable<string> Walk(string root,CancellationToken ct){
        int visited=0,videos=0;var pending=new Stack<(string,int)>();pending.Push((root,0));while(pending.TryPop(out var dir)){
            ct.ThrowIfCancellationRequested();DownloadPaths.CheckLinks(dir.Item1);
            foreach(var path in Directory.EnumerateFileSystemEntries(dir.Item1)){
                ct.ThrowIfCancellationRequested();if(++visited>100000)throw new InvalidDataException("Scan quota");if(!Visible(path))continue;
                if(Directory.Exists(path)){if(dir.Item2>=64)throw new InvalidDataException("Scan depth");pending.Push((path,dir.Item2+1));}
                else if(MediaDirectory.IsVideo(path)){if(++videos>10000)throw new InvalidDataException("Video quota");yield return path;}
            }
        }
    }
    Location MediaLocation(string path){var relative=Path.GetRelativePath(media.RootPath,path);var parts=relative.Split(Path.DirectorySeparatorChar);return new(path,media.RootPath,parts.Length>1?"media:"+parts[0]:"media:",parts.Length>1?parts[0]:"Media");}
    public async ValueTask<Result<bool>> RefreshAsync(bool verify,CancellationToken cancellation){
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(cancellation,stopping.Token);var ct=linked.Token;bool entered=false;
        try{
            await scanGate.WaitAsync(ct);entered=true;if(organizing)return Result<bool>.Ok(false);scanning=true;status="Проверяем видеотеку…";
            State baseline;await gate.WaitAsync(ct);try{baseline=state;}finally{gate.Release();}
            var discovered=new Dictionary<string,Location>(FileSystemPaths.Comparer);var unavailable=new HashSet<string>(FileSystemPaths.Comparer);
            await Task.Run(()=>{
                try{foreach(var path in Walk(media.FolderPath(null),ct))discovered[path]=MediaLocation(path);}
                catch(Exception e)when(e is IOException or UnauthorizedAccessException){unavailable.Add(media.RootPath);}
            },ct);
            var completed=await downloads.ListAsync(ct);
            if(completed.Success)foreach(var job in completed.Value!.Where(j=>j.Job.State==JobState.Completed))foreach(var file in job.Files.Where(f=>MediaDirectory.IsVideo(f.Name))){
                var path=DownloadPaths.Safe(job.Destination,file.Name);if(JournalPaths.Inside(path,media.RootPath)){if(discovered.TryGetValue(path,out var known))discovered[path]=known with{Hint=job.Title};continue;}
                if(baseline.Rows.Any(r=>r.Aliases.Contains(path,FileSystemPaths.Comparer)&&!r.Path.Equals(path,FileSystemPaths.Comparison)))continue;
                if(File.Exists(path))discovered[path]=new(path,job.Destination,"download:"+job.Job.Id,job.Title,job.Title);
            }
            foreach(var row in baseline.Rows.Where(r=>r.Group.StartsWith("linked:",StringComparison.Ordinal)&&File.Exists(r.Path)))discovered.TryAdd(row.Path,new(row.Path,row.Root,row.Group,row.GroupName));
            if(discovered.Count>10000)throw new InvalidDataException("Catalog quota");
            var computed=new List<Row>();var used=new HashSet<Guid>();int checkedFiles=0;
            foreach(var location in discovered.Values.OrderBy(l=>l.Path,FileSystemPaths.Comparer)){
                ct.ThrowIfCancellationRequested();var prior=baseline.Rows.FirstOrDefault(r=>r.Path.Equals(location.Path,FileSystemPaths.Comparison));
                try{
                    var info=new System.IO.FileInfo(location.Path);long bytes=info.Length,modified=info.LastWriteTimeUtc.Ticks;string hash;
                    if(!verify&&prior!=null&&prior.Bytes==bytes&&prior.Modified==modified&&prior.Hash.Length==64)hash=prior.Hash;
                    else if(!verify&&hashCache.TryGetValue(location.Path,out var cached)&&cached.Bytes==bytes&&cached.Modified==modified)hash=cached.Hash;
                    else hash=await HashAsync(location.Path,ct);
                    var after=new System.IO.FileInfo(location.Path);if(after.Length!=bytes||after.LastWriteTimeUtc.Ticks!=modified)throw new IOException("File changing");
                    hashCache[location.Path]=(bytes,modified,hash);
                    if(prior==null){var moved=baseline.Rows.Where(r=>r.Hash==hash&&!used.Contains(r.Id)&&!discovered.ContainsKey(r.Path)&&!File.Exists(r.Path)).ToArray();if(moved.Length==1)prior=moved[0];}
                    var metadata=prior?.Manual==true?prior.Metadata:Guess(location.Path,location.Hint.Length>0?location.Hint:location.GroupName);
                    if(prior?.Manual!=true){var cover=await AutoCoverAsync(location.Path,ct);metadata=metadata with{CoverKey=cover.Length>0?cover:prior?.Metadata.CoverKey??""};}
                    var aliases=prior==null?Array.Empty<string>():prior.Aliases.Append(prior.Path).Distinct(FileSystemPaths.Comparer).TakeLast(64).ToArray();
                    var row=new Row(prior?.Id??Guid.NewGuid(),prior?.Revision??1,location.Path,location.Root,location.Group,location.GroupName,bytes,modified,hash,"available",metadata,prior?.Manual??false,aliases,location.Hint);
                    if(prior!=null&&Changed(prior,row))row=row with{Revision=prior.Revision+1};computed.Add(row);used.Add(row.Id);
                }catch(Exception e)when(e is IOException or UnauthorizedAccessException){if(prior!=null){computed.Add(prior with{Availability="unavailable"});used.Add(prior.Id);}}
                status="Проверено файлов: "+(++checkedFiles);
            }
            foreach(var prior in baseline.Rows.Where(r=>!used.Contains(r.Id))){var availability=unavailable.Contains(prior.Root)||!Directory.Exists(prior.Root)?"unavailable":"missing";computed.Add(prior with{Availability=availability,Revision=prior.Availability==availability?prior.Revision:prior.Revision+1});}
            await gate.WaitAsync(ct);try{
                if(organizing||state.PathEpoch!=baseline.PathEpoch){status="Расположение файлов изменилось; повторяем проверку.";return Result<bool>.Ok(false);}
                var merged=computed.Select(row=>{
                    var current=state.Rows.FirstOrDefault(r=>r.Id==row.Id);var original=baseline.Rows.FirstOrDefault(r=>r.Id==row.Id);
                    if(current==null||original==null||current.Revision==original.Revision)return row;
                    bool physical=original.Path!=row.Path||original.Hash!=row.Hash||original.Bytes!=row.Bytes||original.Modified!=row.Modified||original.Availability!=row.Availability||original.Group!=row.Group;
                    return row with{Metadata=current.Metadata,Manual=current.Manual,Revision=physical?Math.Max(row.Revision,current.Revision)+1:current.Revision};
                }).ToArray();
                if(merged.Length>10000)throw new InvalidDataException("Catalog quota");await SaveAsync(new(merged,state.PathEpoch),ct);
            }finally{gate.Release();}
            if(hashCache.Count>20000)hashCache.Clear();status=unavailable.Count>0?"Часть папок недоступна. Сохранённые записи оставлены в каталоге.":"";return Result<bool>.Ok(true);
        }catch(Exception e)when(e is not OutOfMemoryException){status=e is OperationCanceledException?"Проверка отменена.":"Не удалось проверить весь каталог. Сохранённые записи не удалены; сузьте папку или проверьте доступ.";return Fail<bool>(e);}
        finally{if(entered){scanning=false;scanGate.Release();}}
    }
    static bool Changed(Row old,Row next)=>old.Path!=next.Path||old.Bytes!=next.Bytes||old.Modified!=next.Modified||old.Hash!=next.Hash||old.Availability!=next.Availability||old.Metadata!=next.Metadata||old.Group!=next.Group;
    public async ValueTask<Result<LibraryVideo>> UpdateAsync(Guid video,string version,VideoMetadata metadata,bool automatic,CancellationToken cancellation){
        try{
            if(metadata.Title.Trim().Length is <1 or >512||metadata.Description.Length>8192||metadata.Season is <0 or >999||metadata.Episode is <0 or >9999||metadata.Year is <1800 or >3000)throw new ArgumentException();
            if(metadata.CoverKey.Length>0&&!File.Exists(CoverPath(metadata.CoverKey)))throw new ArgumentException();
            await gate.WaitAsync(cancellation);try{
                var old=state.Rows.SingleOrDefault(r=>r.Id==video);if(old==null)return Result<LibraryVideo>.Fail("not-found","Видео больше нет в каталоге.");if(Version(old)!=version)return Result<LibraryVideo>.Fail("conflict","Запись изменилась. Обновите сведения и повторите правку.");
                var next=old with{Metadata=automatic?Guess(old.Path,old.Hint.Length>0?old.Hint:old.GroupName) with{CoverKey=old.Metadata.CoverKey}:metadata with{Title=metadata.Title.Trim()},Manual=!automatic,Revision=old.Revision+1};await SaveAsync(state with{Rows=state.Rows.Select(r=>r.Id==video?next:r).ToArray()},cancellation);return Result<LibraryVideo>.Ok(Public(next,1));
            }finally{gate.Release();}
        }catch(Exception e)when(e is not OutOfMemoryException){return Fail<LibraryVideo>(e);}
    }
    public async ValueTask<Result<LibraryVideo>> RelinkAsync(Guid video,string version,Guid selectedFile,CancellationToken cancellation){
        try{
            var path=imports.SelectedFile(selectedFile);if(path==null)return Result<LibraryVideo>.Fail("source-expired","Выберите видеофайл заново.");var hash=await HashAsync(path,cancellation);
            await gate.WaitAsync(cancellation);try{
                var old=state.Rows.SingleOrDefault(r=>r.Id==video);if(old==null||Version(old)!=version)return Result<LibraryVideo>.Fail("conflict","Запись изменилась. Обновите сведения.");
                if(hash!=old.Hash)return Result<LibraryVideo>.Fail("different-content","Это другой файл: контрольная сумма не совпала. Выберите исходное видео или импортируйте новый материал.");
                if(state.Rows.Any(r=>r.Id!=video&&r.Path.Equals(path,FileSystemPaths.Comparison)))return Result<LibraryVideo>.Fail("duplicate-location","Этот путь уже относится к другой записи. Обе копии сохранены.");
                var location=JournalPaths.Inside(path,media.RootPath)?MediaLocation(path):new Location(path,Path.GetDirectoryName(path)!,"linked:"+video,"Связанные файлы");var info=new System.IO.FileInfo(path);
                var next=old with{Path=path,Root=location.Root,Group=location.Group,GroupName=location.GroupName,Modified=info.LastWriteTimeUtc.Ticks,Availability="available",Aliases=old.Aliases.Append(old.Path).Distinct(FileSystemPaths.Comparer).TakeLast(64).ToArray(),Manual=true,Revision=old.Revision+1};
                await SaveAsync(new(state.Rows.Select(r=>r.Id==video?next:r).ToArray(),state.PathEpoch+1),cancellation);return Result<LibraryVideo>.Ok(Public(next,1));
            }finally{gate.Release();}
        }catch(Exception e)when(e is not OutOfMemoryException){return Fail<LibraryVideo>(e);}
    }
    public async ValueTask DisposeAsync(){stopping.Cancel();try{await worker;}catch(OperationCanceledException){}await scanGate.WaitAsync();scanGate.Release();await gate.WaitAsync();gate.Release();stopping.Dispose();}
}
