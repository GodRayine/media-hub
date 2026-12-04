using System.Security.Cryptography;
using System.Text.Json;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure.Downloads;
namespace MediaHub.Infrastructure;

public sealed class DocumentRasterizationException(Fault fault):Exception(fault.Code){public Fault Fault {get;}=fault;}

public sealed partial class DocumentLibrary : IDocumentWorkspace,IAsyncDisposable {
    public const long MaxFileBytes=128L*1024*1024;
    internal sealed record Revision(Guid Id,string Hash,long Bytes,Guid[] Parents,DateTimeOffset Created);
    internal sealed record Item(Guid Id,long Serial,string Title,string Format,Guid Preferred,Revision[] Revisions,Guid[] Heads,int Sections,ReadingPosition? Position,ReadingBookmark[] Bookmarks);
    internal sealed record State(Item[] Items);
    sealed record Prepared(DocumentCandidate Candidate,string Path,DateTimeOffset Expires,int Sections);
    readonly SqliteProfile profile;readonly SemaphoreSlim gate=new(1,1);readonly CancellationTokenSource lifetime=new();
    readonly Dictionary<Guid,Prepared> pending=[];State state=new([]);long stateVersion;bool disposed;
    readonly Dictionary<Guid,Fault> recoveryFaults=[];
    public string RootPath {get;}
    public Action<Exception>? Diagnostic {get;set;}
    // Platform host only: Android renders the verified private PDF with PdfRenderer.
    public Func<string,int,int,int,string?,CancellationToken,Task<ReaderRaster>>? PdfRasterizer {get;set;}
    public DocumentLibrary(SqliteProfile profile,string root){this.profile=profile;RootPath=Path.GetFullPath(root);DownloadPaths.CheckLinks(RootPath);Directory.CreateDirectory(RootPath);}
    async Task Load(CancellationToken ct){var snapshot=await profile.ReadDocumentsAsync(ct);stateVersion=snapshot.Version;state=snapshot.Json==null?new([]):JsonSerializer.Deserialize<State>(snapshot.Json)??throw new InvalidDataException("Invalid document catalog");Validate(state);await RecoverImports(ct);await Recover(ct);}
    async Task Save(State next,CancellationToken ct){Validate(next);stateVersion=await profile.WriteDocumentsAsync(stateVersion,JsonSerializer.Serialize(next),ct);state=next;}
    internal static void Validate(State value){
        if(value.Items.Length>4096||value.Items.Select(i=>i.Id).Distinct().Count()!=value.Items.Length)throw new InvalidDataException("Document catalog quota/identity");
        var revisionIds=new HashSet<Guid>();foreach(var i in value.Items){
            if(i.Id==Guid.Empty||i.Serial<=0||i.Title.Length is 0 or >512||i.Format is not ("pdf" or "epub" or "fb2")||i.Revisions.Length is 0 or >4096||i.Revisions.Select(r=>r.Id).Distinct().Count()!=i.Revisions.Length||i.Bookmarks.Length>512)throw new InvalidDataException("Invalid document");
            var known=i.Revisions.ToDictionary(r=>r.Id);foreach(var r in i.Revisions){if(!revisionIds.Add(r.Id)||r.Id==Guid.Empty||r.Hash.Length!=64||!r.Hash.All(Uri.IsHexDigit)||r.Bytes is <=0 or >MaxFileBytes||r.Parents.Length>16||r.Parents.Distinct().Count()!=r.Parents.Length||r.Parents.Any(p=>p==r.Id||!known.ContainsKey(p)))throw new InvalidDataException("Invalid document revision");}
            var remaining=i.Revisions.ToDictionary(r=>r.Id,r=>r.Parents.Length);var children=new Dictionary<Guid,List<Guid>>();foreach(var r in i.Revisions)foreach(var parent in r.Parents){if(!children.TryGetValue(parent,out var list))children[parent]=list=[];list.Add(r.Id);}var ready=new Queue<Guid>(remaining.Where(p=>p.Value==0).Select(p=>p.Key));int visited=0;while(ready.TryDequeue(out var current)){visited++;if(children.TryGetValue(current,out var list))foreach(var child in list)if(--remaining[child]==0)ready.Enqueue(child);}if(visited!=i.Revisions.Length)throw new InvalidDataException("Revision cycle");
            if(!known.ContainsKey(i.Preferred)||i.Heads.Length==0||i.Heads.Distinct().Count()!=i.Heads.Length||i.Heads.Any(h=>!known.ContainsKey(h)))throw new InvalidDataException("Invalid revision heads");
            var expected=i.Revisions.Select(r=>r.Id).Except(i.Revisions.SelectMany(r=>r.Parents)).ToHashSet();if(!expected.SetEquals(i.Heads))throw new InvalidDataException("Revision heads do not match DAG");
        }
    }
    string PathFor(Item item,Revision r)=>DownloadPaths.Safe(RootPath,item.Id.ToString("N")+"/"+r.Id.ToString("N")+"."+item.Format);
    DocumentInfo Public(Item i)=>new(i.Id,i.Serial.ToString(),i.Title,i.Format,i.Preferred,i.Revisions.Select(r=>new DocumentRevision(r.Id,r.Hash,r.Bytes,r.Parents,r.Created,File.Exists(PathFor(i,r)))).ToArray(),i.Heads,i.Sections,i.Position,i.Bookmarks,File.Exists(PathFor(i,i.Revisions.Single(r=>r.Id==i.Preferred)))?recoveryFaults.GetValueOrDefault(i.Id)??importWarning:new("waiting-transfer","Файл версии пока недоступен. Получите копию с устройства или восстановите файл.",true));
    Item Find(Guid id)=>state.Items.SingleOrDefault(i=>i.Id==id)??throw new FileNotFoundException();
    static Result<T> Failure<T>(Exception e)=>e switch{
        DocumentRasterizationException rendering=>new(default,rendering.Fault),
        OperationCanceledException=>Result<T>.Fail("cancelled","Действие отменено.",true),
        FileNotFoundException=>Result<T>.Fail("not-found","Документ или файл версии недоступен.",true),
        DocumentConflictException=>Result<T>.Fail("conflict","Документ изменился во время сохранения. Обновите список версий; готовая рабочая копия сохранена для восстановления.",true),
        UnauthorizedAccessException or IOException=>Result<T>.Fail("waiting-storage","Не удалось прочитать или сохранить файл. Проверьте доступ и свободное место.",true),
        _ when e.GetType().Name.Contains("Password",StringComparison.OrdinalIgnoreCase)=>Result<T>.Fail("password-required","Введите пароль документа. Он не сохраняется в профиле.",false,"password"),
        InvalidDataException or ArgumentException or FormatException or System.Xml.XmlException or OverflowException=>Result<T>.Fail("invalid-document","Формат, размер или структура документа не поддерживаются. Исходный файл сохранён."),
        _=>Result<T>.Fail("document-unavailable","Не удалось открыть документ. Исходник и предыдущие версии сохранены.",true)};
    ValueTask<Result<T>> Run<T>(Func<CancellationToken,Task<Result<T>>> work,CancellationToken ct)=>new(Task.Run(async()=>{
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct,lifetime.Token);bool entered=false;
        try{await gate.WaitAsync(stop.Token);entered=true;ObjectDisposedException.ThrowIf(disposed,this);await Load(stop.Token);return await work(stop.Token);}
        catch(Exception e)when(e is not OutOfMemoryException){try{Diagnostic?.Invoke(e);}catch(Exception diagnostic)when(diagnostic is not OutOfMemoryException){}return Failure<T>(e);}finally{if(entered)gate.Release();}
    },ct));
    public ValueTask<Result<IReadOnlyList<DocumentInfo>>> ListAsync(CancellationToken ct)=>Run<IReadOnlyList<DocumentInfo>>(_=>Task.FromResult(importWarning!=null&&state.Items.Length==0?new Result<IReadOnlyList<DocumentInfo>>(null,importWarning):Result<IReadOnlyList<DocumentInfo>>.Ok(state.Items.Select(Public).OrderBy(i=>i.Title,StringComparer.CurrentCultureIgnoreCase).ToArray())),ct);
    public ValueTask<Result<DocumentInfo>> GetAsync(Guid id,CancellationToken ct)=>Run<DocumentInfo>(_=>Task.FromResult(Result<DocumentInfo>.Ok(Public(Find(id)))),ct);
    public ValueTask<Result<DocumentCandidate>> StageImportAsync(string displayName,Stream source,CancellationToken ct)=>Run<DocumentCandidate>(async token=>{
        foreach(var old in pending.Where(p=>p.Value.Expires<DateTimeOffset.UtcNow&&!committingImports.Contains(p.Key)).ToArray()){if(File.Exists(old.Value.Path))File.Delete(old.Value.Path);pending.Remove(old.Key);}
        if(pending.Count>=16)return Result<DocumentCandidate>.Fail("quota-exceeded","Закройте предыдущие планы импорта.");
        var format=Path.GetExtension(displayName).TrimStart('.').ToLowerInvariant();if(format is not ("pdf" or "epub" or "fb2"))return Result<DocumentCandidate>.Fail("unsupported-format","Выберите PDF, EPUB или FB2.");
        var id=Guid.NewGuid();var path=DownloadPaths.Safe(profile.DirectoryPath,"documents/staging/"+id.ToString("N")+"."+format);Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try{
            long size=0;using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);await using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,FileOptions.Asynchronous)){
                var buffer=new byte[65536];int n;while((n=await source.ReadAsync(buffer,token))>0){size+=n;if(size>MaxFileBytes)throw new InvalidDataException("Document exceeds128MiB");hash.AppendData(buffer,0,n);await file.WriteAsync(buffer.AsMemory(0,n),token);}await file.FlushAsync(token);file.Flush(true);
            }
            if(size==0)throw new InvalidDataException("Empty document");var digest=Convert.ToHexString(hash.GetHashAndReset());
            var metadata=await Inspect(path,format,token);var title=string.IsNullOrWhiteSpace(metadata.Title)?Path.GetFileNameWithoutExtension(displayName):metadata.Title;title=title.Trim();if(title.Length>512)title=title[..512];
            var proof=Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(id+"|"+format+"|"+size+"|"+digest)));
            var candidate=new DocumentCandidate(id,title,format,size,digest,proof,[]);pending.Add(id,new(candidate,path,DateTimeOffset.UtcNow.AddMinutes(10),metadata.Sections));return Result<DocumentCandidate>.Ok(candidate);
        }catch{if(File.Exists(path))File.Delete(path);throw;}
    },ct);
    public ValueTask<Result<DocumentInfo>> ImportAsync(Guid id,string digest,CancellationToken ct)=>Run<DocumentInfo>(async token=>{
        if(!pending.TryGetValue(id,out var prepared)||prepared.Expires<DateTimeOffset.UtcNow||prepared.Candidate.Digest!=digest)return Result<DocumentInfo>.Fail("stale-plan","План импорта устарел. Выберите файл заново.");
        var c=prepared.Candidate;var duplicate=state.Items.FirstOrDefault(i=>i.Revisions.Any(r=>r.Hash==c.Sha256));if(duplicate!=null){File.Delete(prepared.Path);pending.Remove(id);return Result<DocumentInfo>.Ok(Public(duplicate));}
        var revision=new Revision(Guid.NewGuid(),c.Sha256,c.Bytes,[],DateTimeOffset.UtcNow);var item=new Item(Guid.NewGuid(),1,c.Title,c.Format,revision.Id,[revision],[revision.Id],prepared.Sections,null,[]);
        Validate(new([..state.Items,item]));await VerifyFile(prepared.Path,revision,token);
        var journal=ImportJournal(item.Id);Directory.CreateDirectory(Path.GetDirectoryName(journal)!);
        await using(var file=new FileStream(journal+".tmp",FileMode.CreateNew,FileAccess.Write,FileShare.None)){await JsonSerializer.SerializeAsync(file,new InitialImport(id,item),cancellationToken:token);await file.FlushAsync(token);file.Flush(true);}File.Move(journal+".tmp",journal);committingImports.Add(id);
        await CopyImport(item,prepared.Path,token);await Save(new([..state.Items,item]),token);FinishImport(id,prepared.Path,journal);return Result<DocumentInfo>.Ok(Public(item));
    },ct);
    async Task VerifyFile(string path,Revision r,CancellationToken ct){DownloadPaths.CheckLinks(path);if(new System.IO.FileInfo(path).Length!=r.Bytes)throw new InvalidDataException("Revision size changed");await using var data=File.OpenRead(path);if(Convert.ToHexString(await SHA256.HashDataAsync(data,ct))!=r.Hash)throw new InvalidDataException("Revision content changed");}
    async Task<byte[]> Bytes(Item item,Guid revision,CancellationToken ct){var r=item.Revisions.SingleOrDefault(r=>r.Id==revision)??throw new FileNotFoundException();var path=PathFor(item,r);await VerifyFile(path,r,ct);return await File.ReadAllBytesAsync(path,ct);}
    Task Replace(Item item,CancellationToken ct)=>Save(new(state.Items.Select(i=>i.Id==item.Id?item:i).ToArray()),ct);
    public ValueTask<Result<bool>> PositionAsync(Guid id,ReadingPosition position,CancellationToken ct)=>Run<bool>(async token=>{
        var item=Find(id);if(!item.Revisions.Any(r=>r.Id==position.Revision)||position.Section<0||position.Section>=Math.Max(1,item.Sections)||position.Anchor.Length>1024||position.Offset is <0 or >2000000||!double.IsFinite(position.Scale)||position.Scale is <.5 or >3)throw new ArgumentException("Invalid reading position");
        await Replace(item with{Position=position},token);return Result<bool>.Ok(true);
    },ct);
    public ValueTask<Result<DocumentInfo>> BookmarkAsync(Guid id,string version,ReadingBookmark mark,bool remove,CancellationToken ct)=>Run<DocumentInfo>(async token=>{
        var item=Find(id);if(item.Serial.ToString()!=version)return Result<DocumentInfo>.Fail("conflict","Список закладок изменился. Обновите документ.");
        if(mark.Id==Guid.Empty||mark.Title.Length is 0 or >256||!item.Revisions.Any(r=>r.Id==mark.Position.Revision)||mark.Position.Section<0||mark.Position.Section>=Math.Max(1,item.Sections))throw new ArgumentException("Invalid bookmark");
        var next=item with{Serial=item.Serial+1,Bookmarks=remove?item.Bookmarks.Where(b=>b.Id!=mark.Id).ToArray():[..item.Bookmarks.Where(b=>b.Id!=mark.Id),mark]};await Replace(next,token);return Result<DocumentInfo>.Ok(Public(next));
    },ct);
    public ValueTask<Result<bool>> ExportAsync(Guid id,Guid revision,Stream destination,CancellationToken ct)=>Run<bool>(async token=>{
        var item=Find(id);var r=item.Revisions.Single(r=>r.Id==revision);var path=PathFor(item,r);await VerifyFile(path,r,token);await using var input=File.OpenRead(path);await input.CopyToAsync(destination,token);await destination.FlushAsync(token);return Result<bool>.Ok(true);
    },ct);
    public async ValueTask DisposeAsync(){if(disposed)return;lifetime.Cancel();await gate.WaitAsync();try{disposed=true;foreach(var p in pending.Values)if(!committingImports.Contains(p.Candidate.Id)&&File.Exists(p.Path))File.Delete(p.Path);pending.Clear();}finally{gate.Release();lifetime.Dispose();}}
}
