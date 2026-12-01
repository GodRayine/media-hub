using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure.Downloads;
namespace MediaHub.Infrastructure;
public sealed partial class VideoLibrary {
    sealed record PreparedOrganization(OrganizationPlan Public,Guid Video,string Version,DiskFile[] Files);
    readonly Dictionary<Guid,PreparedOrganization> organizationPlans=[];
    readonly SemaphoreSlim organizationGate=new(1,1);
    volatile bool organizing;
    internal Func<Task>? BeforeRetire;
    internal static string Suggested(Row row){
        string Clean(string value){var safe=new string(value.Select(c=>char.IsControl(c)||"<>:\"/\\|?*".Contains(c)?' ':c).ToArray()).Trim(' ','.');if(safe.Length>100)safe=safe[..100].Trim();if(safe.Length==0)safe="Видео";if(new[]{"CON","PRN","AUX","NUL","COM1","COM2","COM3","COM4","COM5","COM6","COM7","COM8","COM9","LPT1","LPT2","LPT3","LPT4","LPT5","LPT6","LPT7","LPT8","LPT9"}.Contains(safe.Split('.')[0],StringComparer.OrdinalIgnoreCase))safe="_"+safe;return safe;}
        var title=Clean(row.Metadata.Title);var suffix=row.Metadata.Episode.HasValue?" - S"+(row.Metadata.Season??1).ToString("D2")+"E"+row.Metadata.Episode.Value.ToString("D2"):row.Metadata.Year.HasValue?" ("+row.Metadata.Year+")":"";
        return Path.Combine(title,row.Metadata.Season.HasValue?"Сезон "+row.Metadata.Season.Value.ToString("D2"):"",title+suffix+Path.GetExtension(row.Path));
    }
    public async ValueTask<Result<OrganizationPlan>> PreviewOrganizationAsync(Guid video,string version,string relativeName,CancellationToken cancellation){
        bool entered=false;
        try{
            await organizationGate.WaitAsync(cancellation);entered=true;Row? row;await gate.WaitAsync(cancellation);try{row=state.Rows.SingleOrDefault(r=>r.Id==video);}finally{gate.Release();}
            if(row==null||Version(row)!=version)return Result<OrganizationPlan>.Fail("conflict","Запись изменилась. Обновите сведения.");
            if(row.Availability!="available")return Result<OrganizationPlan>.Fail("missing-file","Сначала восстановите доступ к исходному файлу.");
            if(relativeName.Replace('\\','/').Split('/').Any(p=>p.StartsWith('.')))throw new ArgumentException();
            var target=DownloadPaths.Safe(media.FolderPath(null),relativeName);
            for(var parent=Path.GetDirectoryName(target);parent!=null&&parent!=media.RootPath;parent=Path.GetDirectoryName(parent)){if(File.Exists(parent)||Directory.Exists(parent)&&!Visible(parent))throw new InvalidDataException("Invalid parent");}if(!Path.GetExtension(target).Equals(Path.GetExtension(row.Path),StringComparison.OrdinalIgnoreCase))throw new ArgumentException();
            var sources=new List<string>{row.Path};foreach(var file in Directory.EnumerateFiles(Path.GetDirectoryName(row.Path)!).Take(10000)){
                if(file.Equals(row.Path,StringComparison.OrdinalIgnoreCase)||!Visible(file))continue;var stem=Path.GetFileNameWithoutExtension(row.Path);var own=Path.GetFileNameWithoutExtension(file);
                if(LocalMediaImport.Companion(file,[row.Path])&&(own.Equals(stem,StringComparison.OrdinalIgnoreCase)||own.StartsWith(stem+".",StringComparison.OrdinalIgnoreCase)))sources.Add(file);
            }
            if(sources.Count>64)throw new InvalidDataException("Companion quota");
            var id=Guid.NewGuid();var items=new List<DiskFile>();var display=new List<FileRelocation>();var blockers=new List<Fault>();long bytes=0;
            for(int i=0;i<sources.Count;i++){
                var source=sources[i];var destination=i==0?target:Path.Combine(Path.GetDirectoryName(target)!,Path.GetFileNameWithoutExtension(target)+Path.GetFileName(source)[Path.GetFileNameWithoutExtension(row.Path).Length..]);
                var relative=Path.GetRelativePath(media.RootPath,destination);_=DownloadPaths.Safe(media.RootPath,relative);var hash=await HashAsync(source,cancellation);var size=new System.IO.FileInfo(source).Length;
                if(i==0&&hash!=row.Hash)return Result<OrganizationPlan>.Fail("stale-source","Видео изменилось. Проверьте файлы и постройте новый план.");
                if(source.Equals(destination,StringComparison.OrdinalIgnoreCase))blockers.Add(new("same-path","Это уже текущее расположение. Для смены только регистра используйте промежуточное имя.",false));
                else if(File.Exists(destination)||Directory.Exists(destination))blockers.Add(new("destination-conflict","Назначение занято. Выберите другое имя; файлы не перезаписываются.",false));
                var backup=Path.Combine(Path.GetDirectoryName(source)!,".mediahub-backup-"+id.ToString("N")+"-"+i+Path.GetExtension(source));
                items.Add(new(source,relative,hash,size,backup));display.Add(new(source,destination,size));bytes=checked(bytes+size);
            }
            if(DownloadPaths.Free(media.RootPath)<bytes+64*1024*1024)blockers.Add(new("no-space","Недостаточно места для проверенной копии.",true));
            foreach(var old in organizationPlans.Where(p=>p.Value.Public.Expires<DateTimeOffset.UtcNow).Select(p=>p.Key).ToArray())organizationPlans.Remove(old);if(organizationPlans.Count>=64)throw new InvalidDataException("Plan quota");
            var digest=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new{video,version,id,items}))));var plan=new OrganizationPlan(id,digest,DateTimeOffset.UtcNow.AddMinutes(15),bytes,display.AsReadOnly(),blockers.AsReadOnly());organizationPlans[id]=new(plan,video,version,items.ToArray());return Result<OrganizationPlan>.Ok(plan);
        }catch(Exception e)when(e is not OutOfMemoryException){return Fail<OrganizationPlan>(e);}finally{if(entered)organizationGate.Release();}
    }
    public async ValueTask<Result<FileOperation>> CommitOrganizationAsync(Guid plan,string digest,CancellationToken cancellation){
        bool entered=false;DiskOperation? operation=null;
        try{
            await organizationGate.WaitAsync(cancellation);entered=true;
            var previous=(await profile.ReadOperationsAsync()).FirstOrDefault(o=>o.Id==plan);if(previous?.State=="completed")return previous.Digest==digest?Result<FileOperation>.Ok(OperationPublic(previous)):Result<FileOperation>.Fail("stale-plan","Контрольная сумма плана не совпала.");
            if(!organizationPlans.TryGetValue(plan,out var prepared)||prepared.Public.Digest!=digest||prepared.Public.Expires<DateTimeOffset.UtcNow||prepared.Public.Blockers.Count>0)return Result<FileOperation>.Fail("stale-plan","Постройте новый план размещения.");
            await gate.WaitAsync(cancellation);try{var row=state.Rows.SingleOrDefault(r=>r.Id==prepared.Video);if(row==null||Version(row)!=prepared.Version)return Result<FileOperation>.Fail("conflict","Запись изменилась. Постройте новый план.");}finally{gate.Release();}
            operation=previous??new(plan,"move","copying",DownloadPaths.Safe(media.RootPath,".mediahub-move-"+plan.ToString("N")+".partial"),media.RootPath,prepared.Files,prepared.Video,"Копирование перед переносом",digest);
            organizing=true;await profile.WriteOperationAsync(operation);return await FinishMoveAsync(operation,false,cancellation);
        }catch(Exception e)when(e is not OutOfMemoryException){if(operation!=null)await InterruptMoveAsync(operation);return Fail<FileOperation>(e);}finally{organizing=false;if(entered)organizationGate.Release();}
    }
    async Task InterruptMoveAsync(DiskOperation operation){try{await profile.WriteOperationAsync(operation with{State="interrupted",Message="Перенос прерван. Копии сохранены; можно продолжить или восстановить исходное расположение."});}catch(Exception e)when(e is not OutOfMemoryException){}}
    async ValueTask<Result<FileOperation>> FinishMoveAsync(DiskOperation operation,bool restore,CancellationToken ct){
        if(operation.Kind!="move"||operation.Destination!=media.RootPath||operation.Files.Length is <1 or >64)throw new InvalidDataException("Invalid move journal");
        var expectedStage=Path.Combine(media.RootPath,".mediahub-move-"+operation.Id.ToString("N")+".partial");if(operation.Stage!=expectedStage)throw new InvalidDataException("Invalid move stage");
        foreach(var file in operation.Files){_=DownloadPaths.Safe(media.RootPath,file.Relative);DownloadPaths.CheckLinks(file.Source);var expected=Path.Combine(Path.GetDirectoryName(file.Source)!,".mediahub-backup-"+operation.Id.ToString("N")+"-"+Array.IndexOf(operation.Files,file)+Path.GetExtension(file.Source));if(file.Backup!=expected)throw new InvalidDataException("Invalid recovery path");}
        if(restore){
            // Preflight every path before restoring any file; never overwrite a new source.
            foreach(var file in operation.Files){ct.ThrowIfCancellationRequested();if(File.Exists(file.Source)){if(await HashAsync(file.Source,ct)!=file.Hash)throw new IOException("Original path occupied");}else if(!File.Exists(file.Backup)||await HashAsync(file.Backup,ct)!=file.Hash)throw new IOException("Recovery file unavailable");}
            foreach(var file in operation.Files)if(!File.Exists(file.Source)){DownloadPaths.CheckLinks(file.Backup);File.Move(file.Backup,file.Source,false);if(OperatingSystem.IsWindows())File.SetAttributes(file.Source,File.GetAttributes(file.Source)&~FileAttributes.Hidden);}
            await SetOrganizedPathAsync(operation.Video,operation.Files[0].Source,operation.Files[0].Hash,ct);operation=operation with{State="restored",Message="Исходное расположение восстановлено. Новая копия оставлена; дубликаты доступны в каталоге."};await profile.WriteOperationAsync(operation);return Result<FileOperation>.Ok(OperationPublic(operation));
        }
        Directory.CreateDirectory(operation.Stage);DownloadPaths.CheckLinks(operation.Stage);
        foreach(var file in operation.Files){
            ct.ThrowIfCancellationRequested();var target=DownloadPaths.Safe(media.RootPath,file.Relative);if(File.Exists(target)){if(await HashAsync(target,ct)!=file.Hash)throw new IOException("Destination occupied");continue;}
            if(!File.Exists(file.Source)||await HashAsync(file.Source,ct)!=file.Hash)throw new IOException("Source changed");
            var staged=DownloadPaths.Safe(operation.Stage,file.Relative);Directory.CreateDirectory(Path.GetDirectoryName(staged)!);
            if(File.Exists(staged)&&await HashAsync(staged,ct)!=file.Hash)File.Delete(staged);
            if(!File.Exists(staged)){
                await using var input=new FileStream(file.Source,FileMode.Open,FileAccess.Read,FileShare.Read,1024*1024,FileOptions.Asynchronous|FileOptions.SequentialScan);
                await using var output=new FileStream(staged,FileMode.CreateNew,FileAccess.Write,FileShare.None,1024*1024,FileOptions.Asynchronous|FileOptions.SequentialScan);await input.CopyToAsync(output,1024*1024,ct);await output.FlushAsync(ct);output.Flush(true);
            }
            if(await HashAsync(staged,ct)!=file.Hash)throw new IOException("Copy mismatch");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);DownloadPaths.CheckLinks(target);File.Move(staged,target,false);
        }
        operation=operation with{State="published",Message="Копии проверены. Завершаем перенос исходников в восстановимые резервные файлы."};await profile.WriteOperationAsync(operation);
        if(BeforeRetire!=null)await BeforeRetire();ct.ThrowIfCancellationRequested();
        foreach(var file in operation.Files){if(await HashAsync(DownloadPaths.Safe(media.RootPath,file.Relative),ct)!=file.Hash)throw new IOException("Published copy changed");}
        foreach(var file in operation.Files){
            ct.ThrowIfCancellationRequested();if(File.Exists(file.Backup)){if(await HashAsync(file.Backup,ct)!=file.Hash||File.Exists(file.Source))throw new IOException("Recovery conflict");continue;}
            if(!File.Exists(file.Source)||await HashAsync(file.Source,ct)!=file.Hash)throw new IOException("Source changed before retirement");DownloadPaths.CheckLinks(file.Backup);File.Move(file.Source,file.Backup,false);if(OperatingSystem.IsWindows())File.SetAttributes(file.Backup,File.GetAttributes(file.Backup)|FileAttributes.Hidden);
        }
        await SetOrganizedPathAsync(operation.Video,DownloadPaths.Safe(media.RootPath,operation.Files[0].Relative),operation.Files[0].Hash,ct);
        operation=operation with{State="completed",Message="Перенос завершён. Исходные данные сохранены в восстановимых резервных файлах."};await profile.WriteOperationAsync(operation);
        JournalPaths.CleanStage(media.RootPath,operation);return Result<FileOperation>.Ok(OperationPublic(operation));
    }
    async Task SetOrganizedPathAsync(Guid video,string path,string hash,CancellationToken ct){
        await gate.WaitAsync(ct);try{
            var old=state.Rows.Single(r=>r.Id==video);var location=JournalPaths.Inside(path,media.RootPath)?MediaLocation(path):new Location(path,Path.GetDirectoryName(path)!,"linked:"+video,"Связанные файлы");var info=new System.IO.FileInfo(path);
            var row=old with{Path=path,Root=location.Root,Group=location.Group,GroupName=location.GroupName,Hash=hash,Bytes=info.Length,Modified=info.LastWriteTimeUtc.Ticks,Availability="available",Manual=true,Revision=old.Revision+1,Aliases=old.Aliases.Append(old.Path).Distinct(StringComparer.OrdinalIgnoreCase).TakeLast(64).ToArray()};
            var others=state.Rows.Where(r=>r.Id!=video&&r.Path.Equals(path,StringComparison.OrdinalIgnoreCase)).ToArray();
            if(others.Any(r=>r.Manual&&r.Metadata!=old.Metadata))throw new InvalidDataException("Another manually edited record owns destination");
            await SaveAsync(new(state.Rows.Where(r=>r.Id==video||!others.Any(o=>o.Id==r.Id)).Select(r=>r.Id==video?row:r).ToArray(),state.PathEpoch+1),ct);
        }finally{gate.Release();}
    }
    async Task RecoverMovesAsync(CancellationToken ct){foreach(var operation in (await profile.ReadOperationsAsync()).Where(o=>o.Kind=="move"&&o.State is "copying" or "published")){ct.ThrowIfCancellationRequested();await InterruptMoveAsync(operation);}}
    public async ValueTask<Result<FileOperation>> ResumeAsync(Guid operation,bool restore,CancellationToken cancellation){
        bool entered=false;DiskOperation? found=null;try{
            await organizationGate.WaitAsync(cancellation);entered=true;found=(await profile.ReadOperationsAsync()).SingleOrDefault(o=>o.Id==operation&&o.Kind=="move");if(found==null)return Result<FileOperation>.Fail("not-found","Операция не найдена.");
            organizing=true;return await FinishMoveAsync(found,restore,cancellation);
        }catch(Exception e)when(e is not OutOfMemoryException){if(found!=null)await InterruptMoveAsync(found);return Fail<FileOperation>(e);}finally{organizing=false;if(entered)organizationGate.Release();}
    }
}
