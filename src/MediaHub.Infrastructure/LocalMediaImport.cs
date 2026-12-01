using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure.Downloads;
namespace MediaHub.Infrastructure;

// Copy-only import. One complete directory is published atomically on the media volume.
public sealed class LocalMediaImport(MediaDirectory directory,SqliteProfile? profile=null) : ILocalMediaImport {
    sealed record Source(string Path,ImportSource Public,DateTimeOffset Expires);
    sealed record Input(string Path,string Relative,long Bytes,long Modified,string Hash);
    sealed class Prepared(ImportPlan plan,Input[] files,string? folder,string name){
        public readonly ImportPlan Plan=plan;public readonly Input[] Files=files;public readonly string? Folder=folder;public readonly string Name=name;
        public ImportReceipt? Receipt;public ImportProgress Progress=new("ready",0,plan.Bytes,0,files.Length);
    }
    readonly ConcurrentDictionary<Guid,Source> sources=new();
    readonly ConcurrentDictionary<Guid,Prepared> plans=new();
    readonly SemaphoreSlim operations=new(1,1);
    internal Func<string,Task>? BeforePublish;
    internal Func<Task>? AfterPublish;
    static bool Inside(string path,string parent)=>string.Equals(path,parent,StringComparison.OrdinalIgnoreCase)||path.StartsWith(parent.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
    static bool Visible(string path)=>!Path.GetFileName(path).StartsWith('.')&&(File.GetAttributes(path)&(FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint))==0;
    static async Task<string> HashAsync(string path,CancellationToken ct){
        DownloadPaths.CheckLinks(path);await using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,1024*1024,FileOptions.Asynchronous|FileOptions.SequentialScan);
        return Convert.ToHexString(await SHA256.HashDataAsync(input,ct));
    }
    static Result<T> Failure<T>(Exception e)=>e switch{
        OperationCanceledException=>Result<T>.Fail("cancelled","Импорт отменён. Исходные файлы сохранены."),
        FileNotFoundException or DirectoryNotFoundException=>Result<T>.Fail("source-missing","Источник или папка назначения больше не доступны. Выберите их заново."),
        InvalidDataException or ArgumentException=>Result<T>.Fail("invalid-input","Проверьте источник и имя новой папки. Нужны видеофайлы и обычное имя без разделителей/служебных символов."),
        _=>Result<T>.Fail("storage-unavailable","Не удалось завершить импорт. Проверьте доступ и свободное место; исходные файлы сохранены.",true)
    };
    static async ValueTask<Result<T>> Background<T>(Func<ValueTask<Result<T>>> work,CancellationToken ct){
        try{return await Task.Run(async()=>await work(),ct).ConfigureAwait(false);}catch(OperationCanceledException e){return Failure<T>(e);}
    }
    internal ValueTask<Result<ImportSource>> SelectAsync(string path,CancellationToken cancellation)=>Background(()=>SelectCoreAsync(path,cancellation,false),cancellation);
    internal ValueTask<Result<ImportSource>> SelectLibraryFileAsync(string path,CancellationToken ct)=>Background(()=>SelectCoreAsync(path,ct,true),ct);
    async ValueTask<Result<ImportSource>> SelectCoreAsync(string path,CancellationToken cancellation,bool allowMedia){
        try{
            cancellation.ThrowIfCancellationRequested();path=Path.GetFullPath(path);DownloadPaths.CheckLinks(path);
            bool isDirectory=Directory.Exists(path);if(allowMedia&&isDirectory)return Result<ImportSource>.Fail("invalid-input","Выберите один видеофайл, а не папку.");if(!isDirectory&&!File.Exists(path))throw new FileNotFoundException();
            if(!Visible(path))return Result<ImportSource>.Fail("unsupported-source","Скрытые и служебные источники не импортируются. Выберите обычный видеофайл или папку.");
            if(!allowMedia&&(Inside(path,directory.RootPath)||isDirectory&&Inside(directory.RootPath,path)))return Result<ImportSource>.Fail("overlapping-root","Выберите источник вне Media, который не содержит сам медиакаталог. Видео внутри Media уже отображаются в медиатеке.");
            if(!isDirectory&&!MediaDirectory.IsVideo(path))throw new InvalidDataException();
            foreach(var old in sources.Where(p=>p.Value.Expires<DateTimeOffset.UtcNow))sources.TryRemove(old.Key,out _);
            if(sources.Count>=16)return Result<ImportSource>.Fail("quota-exceeded","Слишком много выбранных источников. Повторите позже.");
            cancellation.ThrowIfCancellationRequested();var value=new ImportSource(Guid.NewGuid(),Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar)),isDirectory);sources[value.Id]=new(path,value,DateTimeOffset.UtcNow.AddMinutes(15));
            return await ValueTask.FromResult(Result<ImportSource>.Ok(value));
        }catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or OperationCanceledException or Microsoft.Data.Sqlite.SqliteException){return Failure<ImportSource>(e);}
    }
    string Target(string? folder,string name){
        if(string.IsNullOrWhiteSpace(name)||name.StartsWith('.')||name.Contains('/')||name.Contains('\\'))throw new InvalidDataException();
        return DownloadPaths.Safe(directory.FolderPath(folder),name);
    }
    internal string? SelectedFile(Guid id)=>sources.TryGetValue(id,out var source)&&!source.Public.IsDirectory&&source.Expires>DateTimeOffset.UtcNow?source.Path:null;
    internal static bool Companion(string path,IReadOnlyList<string> videos){
        var ext=Path.GetExtension(path).ToLowerInvariant();if(ext is not (".srt" or ".ass" or ".ssa" or ".vtt" or ".sub" or ".idx" or ".sup" or ".png" or ".jpg" or ".jpeg" or ".nfo"))return false;
        var stem=Path.GetFileNameWithoutExtension(path);bool art=ext is ".png" or ".jpg" or ".jpeg" or ".nfo";
        if(art&&stem.ToLowerInvariant() is "cover" or "poster" or "folder" or "tvshow")return videos.Any(v=>Path.GetDirectoryName(v)==Path.GetDirectoryName(path));
        var matches=videos.Where(v=>stem.Equals(Path.GetFileNameWithoutExtension(v),StringComparison.OrdinalIgnoreCase)||!art&&stem.StartsWith(Path.GetFileNameWithoutExtension(v)+".",StringComparison.OrdinalIgnoreCase)).ToArray();
        return matches.Any(v=>Path.GetDirectoryName(v)==Path.GetDirectoryName(path))||matches.Length==1;
    }
    static IEnumerable<string> Scan(Source source,CancellationToken ct){
        if(!source.Public.IsDirectory){
            yield return source.Path;foreach(var path in Directory.EnumerateFiles(Path.GetDirectoryName(source.Path)!).Take(10000)){ct.ThrowIfCancellationRequested();if(path!=source.Path&&Visible(path)&&Companion(path,[source.Path]))yield return path;}yield break;
        }
        int visited=0;var files=new List<string>();var pending=new Stack<(string,int)>();pending.Push((source.Path,0));
        while(pending.TryPop(out var next)){
            DownloadPaths.CheckLinks(next.Item1);
            foreach(var path in Directory.EnumerateFileSystemEntries(next.Item1)){
                ct.ThrowIfCancellationRequested();if(++visited>10000)throw new ImportQuotaException();if(!Visible(path))continue;
                if(Directory.Exists(path)){if(next.Item2>=32)throw new ImportQuotaException();pending.Push((path,next.Item2+1));}else files.Add(path);
            }
        }
        var videos=files.Where(MediaDirectory.IsVideo).ToArray();if(videos.Length>500)throw new ImportQuotaException();
        var chosen=files.Where(p=>MediaDirectory.IsVideo(p)||Companion(p,videos)).ToArray();if(chosen.Length>2500)throw new ImportQuotaException();foreach(var path in chosen)yield return path;
    }
    sealed class ImportQuotaException : Exception;
    public ValueTask<Result<ImportPlan>> PreviewAsync(Guid source,string? folder,string name,CancellationToken cancellation)=>Background(()=>PreviewCoreAsync(source,folder,name,cancellation),cancellation);
    async ValueTask<Result<ImportPlan>> PreviewCoreAsync(Guid source,string? folder,string name,CancellationToken cancellation){
        bool entered=false;
        try{
            await operations.WaitAsync(cancellation);entered=true;
            if(!sources.TryGetValue(source,out var selected)||selected.Expires<DateTimeOffset.UtcNow)return Result<ImportPlan>.Fail("source-expired","Выберите источник заново.");
            var target=Target(folder,name);var inputs=new List<Input>();var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);long bytes=0;
            var candidates=Scan(selected,cancellation).ToArray();
            foreach(var path in candidates){
                cancellation.ThrowIfCancellationRequested();DownloadPaths.CheckLinks(path);
                var relative=selected.Public.IsDirectory?Path.GetRelativePath(selected.Path,path):Path.GetFileName(path);_=DownloadPaths.Safe(target,relative);
                if(!names.Add(relative.Replace('\\','/')))return Result<ImportPlan>.Fail("case-conflict","В источнике есть имена, различающиеся только регистром. Исправьте их до импорта.");
                var before=new System.IO.FileInfo(path);long size=before.Length,modified=before.LastWriteTimeUtc.Ticks;var hash=await HashAsync(path,cancellation);var after=new System.IO.FileInfo(path);
                if(after.Length!=size||after.LastWriteTimeUtc.Ticks!=modified)return Result<ImportPlan>.Fail("stale-source","Источник меняется. Дождитесь окончания записи и повторите проверку.");
                inputs.Add(new(path,relative,size,modified,hash));bytes=checked(bytes+size);
            }
            inputs.Sort((a,b)=>StringComparer.OrdinalIgnoreCase.Compare(a.Relative,b.Relative));var rows=new List<ImportFile>();bool identical=Directory.Exists(target)&&inputs.Count>0;
            foreach(var input in inputs){var destination=DownloadPaths.Safe(target,input.Relative);bool same=File.Exists(destination)&&new System.IO.FileInfo(destination).Length==input.Bytes&&await HashAsync(destination,cancellation)==input.Hash;rows.Add(new(input.Relative,input.Bytes,input.Hash,same));identical&=same;}
            var blockers=new List<Fault>();if(!inputs.Any(i=>MediaDirectory.IsVideo(i.Path)))blockers.Add(new("no-video","В выбранной папке нет поддерживаемых видеофайлов.",false));
            if((Directory.Exists(target)||File.Exists(target))&&!identical)blockers.Add(new("destination-conflict","Папка назначения уже существует с другим содержимым. Укажите новое имя; существующие файлы не перезаписываются.",false));
            if(!identical&&DownloadPaths.Free(directory.RootPath)<bytes+64*1024*1024)blockers.Add(new("no-space","Недостаточно места для проверенной копии.",true));
            foreach(var old in plans.Where(p=>p.Value.Plan.Expires<DateTimeOffset.UtcNow))plans.TryRemove(old.Key,out _);
            if(plans.Count>=64)return Result<ImportPlan>.Fail("quota-exceeded","Слишком много планов импорта. Повторите позже.");
            var id=Guid.NewGuid();var digest=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new{source,folder,name,id,rows}))));
            var plan=new ImportPlan(id,digest,DateTimeOffset.UtcNow.AddMinutes(15),target,bytes,rows.AsReadOnly(),blockers.AsReadOnly());plans[id]=new(plan,inputs.ToArray(),folder,name);return Result<ImportPlan>.Ok(plan);
        }catch(ImportQuotaException){return Result<ImportPlan>.Fail("quota-exceeded","Источник слишком большой: выберите отдельную папку (до500 видео,10000 записей и32 уровней).");}
        catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or OperationCanceledException or OverflowException){return Failure<ImportPlan>(e);}
        finally{if(entered)operations.Release();}
    }
    public ValueTask<Result<ImportProgress>> ProgressAsync(Guid plan,CancellationToken cancellation){
        if(cancellation.IsCancellationRequested)return ValueTask.FromResult(Failure<ImportProgress>(new OperationCanceledException()));
        return ValueTask.FromResult(plans.TryGetValue(plan,out var value)?Result<ImportProgress>.Ok(Volatile.Read(ref value.Progress)):Result<ImportProgress>.Fail("plan-expired","План импорта недоступен."));
    }
    public ValueTask<Result<ImportReceipt>> CommitAsync(Guid plan,string digest,CancellationToken cancellation)=>Background(()=>CommitCoreAsync(plan,digest,cancellation),cancellation);
    async ValueTask<Result<ImportReceipt>> CommitCoreAsync(Guid plan,string digest,CancellationToken cancellation){
        bool entered=false;string? stage=null;Prepared? prepared=null;DiskOperation? journal=null;
        try{
            await operations.WaitAsync(cancellation);entered=true;
            if(!plans.TryGetValue(plan,out prepared)&&profile!=null){var prior=(await profile.ReadOperationsAsync()).FirstOrDefault(o=>o.Id==plan&&o.Kind=="import"&&o.State=="completed"&&o.Message==digest);if(prior!=null)return Result<ImportReceipt>.Ok(new(plan,prior.Destination,prior.Files.Length,0,prior.Files.Sum(f=>f.Bytes)));}
            if(prepared==null||prepared.Plan.Digest!=digest)return Result<ImportReceipt>.Fail("stale-plan","План импорта недоступен или изменён. Повторите проверку.");
            if(prepared.Receipt!=null)return Result<ImportReceipt>.Ok(prepared.Receipt);
            if(prepared.Plan.Expires<DateTimeOffset.UtcNow||prepared.Plan.Blockers.Count>0)return Result<ImportReceipt>.Fail("stale-plan","Проверьте источник и назначение заново.");
            var target=Target(prepared.Folder,prepared.Name);if(target!=prepared.Plan.Destination)throw new InvalidDataException();
            bool identical=prepared.Plan.Files.All(f=>f.Identical);
            if(identical){
                foreach(var input in prepared.Files){if(await HashAsync(input.Path,cancellation)!=input.Hash||await HashAsync(DownloadPaths.Safe(target,input.Relative),cancellation)!=input.Hash)return Result<ImportReceipt>.Fail("stale-source","Содержимое изменилось после проверки. Постройте новый план.");}
                prepared.Receipt=new(plan,target,0,prepared.Files.Length,0);Volatile.Write(ref prepared.Progress,new("completed",0,0,prepared.Files.Length,prepared.Files.Length));return Result<ImportReceipt>.Ok(prepared.Receipt);
            }
            if(Directory.Exists(target)||File.Exists(target))return Result<ImportReceipt>.Fail("destination-conflict","Назначение появилось после проверки. Существующие файлы сохранены; выберите новое имя.");
            if(DownloadPaths.Free(directory.RootPath)<prepared.Plan.Bytes+64*1024*1024)return Result<ImportReceipt>.Fail("no-space","Недостаточно места для импорта.",true);
            stage=DownloadPaths.Safe(directory.RootPath,".mediahub-import-"+plan.ToString("N")+".partial");
            journal=new(plan,"import","copying",stage,target,prepared.Files.Select(f=>new DiskFile(f.Path,f.Relative,f.Hash,f.Bytes)).ToArray(),Message:digest);if(profile!=null)await profile.WriteOperationAsync(journal);
            if(Directory.Exists(stage)){JournalPaths.CleanStage(directory.RootPath,journal);}Directory.CreateDirectory(stage);long copied=0;int done=0;
            foreach(var input in prepared.Files){
                cancellation.ThrowIfCancellationRequested();DownloadPaths.CheckLinks(input.Path);var info=new System.IO.FileInfo(input.Path);
                if(info.Length!=input.Bytes||info.LastWriteTimeUtc.Ticks!=input.Modified)return Result<ImportReceipt>.Fail("stale-source","Источник изменился после проверки. Постройте новый план.");
                var destination=DownloadPaths.Safe(stage,input.Relative);Directory.CreateDirectory(Path.GetDirectoryName(destination)!);DownloadPaths.CheckLinks(destination);
                using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                await using(var sourceFile=new FileStream(input.Path,FileMode.Open,FileAccess.Read,FileShare.Read,1024*1024,FileOptions.Asynchronous|FileOptions.SequentialScan))
                await using(var targetFile=new FileStream(destination,FileMode.CreateNew,FileAccess.Write,FileShare.None,1024*1024,FileOptions.Asynchronous|FileOptions.SequentialScan)){
                    var buffer=new byte[1024*1024];int length;long received=0;
                    while((length=await sourceFile.ReadAsync(buffer,cancellation))>0){if(received+length>input.Bytes)throw new InvalidDataException();await targetFile.WriteAsync(buffer.AsMemory(0,length),cancellation);hash.AppendData(buffer,0,length);received+=length;Volatile.Write(ref prepared.Progress,new("copying",copied+received,prepared.Plan.Bytes,done,prepared.Files.Length));}
                    if(received!=input.Bytes||Convert.ToHexString(hash.GetHashAndReset())!=input.Hash)return Result<ImportReceipt>.Fail("stale-source","Источник изменился после проверки. Копия не добавлена в медиатеку.");
                    await targetFile.FlushAsync(cancellation);targetFile.Flush(true);
                }
                Volatile.Write(ref prepared.Progress,new("verifying",copied+input.Bytes,prepared.Plan.Bytes,done,prepared.Files.Length));if(await HashAsync(destination,cancellation)!=input.Hash)throw new IOException("Copy integrity mismatch");copied+=input.Bytes;done++;
            }
            if(BeforePublish!=null)await BeforePublish(target);
            cancellation.ThrowIfCancellationRequested();DownloadPaths.CheckLinks(stage);DownloadPaths.CheckLinks(Path.GetDirectoryName(target)!);
            journal=journal! with{State="publishing"};if(profile!=null)await profile.WriteOperationAsync(journal);
            Directory.Move(stage,target);stage=null;if(AfterPublish!=null)await AfterPublish();journal=journal with{State="completed"};if(profile!=null)await profile.WriteOperationAsync(journal);prepared.Receipt=new(plan,target,prepared.Files.Length,0,copied);Volatile.Write(ref prepared.Progress,new("completed",copied,copied,done,done));return Result<ImportReceipt>.Ok(prepared.Receipt);
        }catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or OperationCanceledException or Microsoft.Data.Sqlite.SqliteException){return Failure<ImportReceipt>(e);}
        finally{
            if(stage!=null&&journal!=null)try{
                JournalPaths.CleanStage(directory.RootPath,journal);if(profile!=null)await profile.WriteOperationAsync(journal with{State="cancelled"});
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
            if(prepared!=null&&prepared.Receipt==null)Volatile.Write(ref prepared.Progress,new("stopped",0,prepared.Plan.Bytes,0,prepared.Files.Length));
            if(entered)operations.Release();
        }
    }
    internal async Task RecoverAsync(CancellationToken ct){
        if(profile==null)return;await operations.WaitAsync(ct);try{
            foreach(var op in (await profile.ReadOperationsAsync()).Where(o=>o.Kind=="import"&&o.State is "copying" or "publishing")){
                ct.ThrowIfCancellationRequested();if(!JournalPaths.Inside(op.Destination,directory.RootPath))continue;
                try{
                    if(op.State=="publishing"&&!Directory.Exists(op.Stage)&&Directory.Exists(op.Destination)){
                        bool valid=true;foreach(var file in op.Files){var target=DownloadPaths.Safe(op.Destination,file.Relative);if(!File.Exists(target)||await HashAsync(target,ct)!=file.Hash){valid=false;break;}}
                        await profile.WriteOperationAsync(op with{State=valid?"completed":"needs-review"});
                    }else{JournalPaths.CleanStage(directory.RootPath,op);await profile.WriteOperationAsync(op with{State="interrupted"});}
                }catch(Exception e)when(e is IOException or UnauthorizedAccessException or InvalidDataException){await profile.WriteOperationAsync(op with{State="needs-review"});}
            }
        }finally{operations.Release();}
    }

}
