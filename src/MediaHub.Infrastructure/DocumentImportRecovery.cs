using System.Text.Json;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure.Downloads;
namespace MediaHub.Infrastructure;

public sealed partial class DocumentLibrary {
    sealed record InitialImport(Guid Candidate,Item Item);
    readonly HashSet<Guid> committingImports=[];Fault? importWarning;
    string ImportJournal(Guid id)=>DownloadPaths.Safe(profile.DirectoryPath,"documents/imports/"+id.ToString("N")+".json");
    async Task CopyImport(Item item,string source,CancellationToken ct){
        var revision=item.Revisions.Single();var final=PathFor(item,revision);Directory.CreateDirectory(Path.GetDirectoryName(final)!);
        if(File.Exists(final)){await VerifyFile(final,revision,ct);return;}
        var writing=final+".importing";
        if(File.Exists(writing)){DownloadPaths.CheckLinks(writing);File.Delete(writing);}
        await VerifyFile(source,revision,ct);
        await using(var input=File.OpenRead(source))await using(var output=new FileStream(writing,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,FileOptions.Asynchronous)){await input.CopyToAsync(output,ct);await output.FlushAsync(ct);output.Flush(true);}
        await VerifyFile(writing,revision,ct);File.Move(writing,final);
    }
    void FinishImport(Guid candidate,string stage,string journal){
        if(File.Exists(stage))File.Delete(stage);File.Delete(journal);committingImports.Remove(candidate);pending.Remove(candidate);
    }
    async Task RecoverImports(CancellationToken ct){
        importWarning=null;var directory=DownloadPaths.Safe(profile.DirectoryPath,"documents/imports");if(!Directory.Exists(directory))return;
        int inspected=0;
        foreach(var path in Directory.EnumerateFiles(directory,"*.json").Take(65)){
            try{
                ct.ThrowIfCancellationRequested();if(++inspected>64)throw new InvalidDataException("Import recovery quota");DownloadPaths.CheckLinks(path);if(new System.IO.FileInfo(path).Length>32768)throw new InvalidDataException("Import journal quota");
                var journal=JsonSerializer.Deserialize<InitialImport>(await File.ReadAllTextAsync(path,ct));
                if(journal?.Item is not {} item||journal.Candidate==Guid.Empty||item.Revisions is not {Length:1}||item.Heads is not {Length:1}||item.Bookmarks is not {Length:0}||item.Position!=null||item.Title==null||item.Serial!=1||Path.GetFileNameWithoutExtension(path)!=item.Id.ToString("N"))throw new InvalidDataException("Import journal identity");
                var revision=item.Revisions[0];if(revision==null||revision.Hash==null||revision.Parents is not {Length:0})throw new InvalidDataException("Initial revision");Validate(new([item]));
                committingImports.Add(journal.Candidate);var stage=DownloadPaths.Safe(profile.DirectoryPath,"documents/staging/"+journal.Candidate.ToString("N")+"."+item.Format);
                var known=state.Items.SingleOrDefault(i=>i.Id==item.Id);
                if(known!=null){var root=known.Revisions.SingleOrDefault(r=>r.Id==revision.Id);if(root==null||root.Hash!=revision.Hash||root.Bytes!=revision.Bytes||root.Parents.Length!=0)throw new InvalidDataException("Import identity collision");}
                await CopyImport(item,stage,ct);if(known==null)await Save(new([..state.Items,item]),ct);FinishImport(journal.Candidate,stage,path);
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException or Microsoft.Data.Sqlite.SqliteException){
                importWarning=new("recovery-pending","Незавершённый импорт сохранён для восстановления. Проверьте доступ к хранилищу и свободное место, затем обновите библиотеку. Прежние документы доступны.",true);
            }
        }
    }
}
