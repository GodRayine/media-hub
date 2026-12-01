using System.Text;
using System.Text.Json;
namespace MediaHub.Infrastructure;
public sealed partial class SqliteProfile {
    internal Task<string?> ReadLibraryAsync()=>Submit(()=>{using var cmd=db.CreateCommand();cmd.CommandText="SELECT json FROM library_state WHERE id=1";return cmd.ExecuteScalar() as string;});
    internal Task WriteLibraryAsync(string json,CancellationToken ct=default){
        if(Encoding.UTF8.GetByteCount(json)>32*1024*1024)throw new InvalidDataException("Library quota");using var parsed=JsonDocument.Parse(json);
        return Submit(()=>{using var cmd=db.CreateCommand();cmd.CommandText="INSERT INTO library_state VALUES(1,$json) ON CONFLICT(id) DO UPDATE SET json=$json";cmd.Parameters.AddWithValue("$json",json);cmd.ExecuteNonQuery();return true;},ct);
    }
    internal Task<IReadOnlyList<DiskOperation>> ReadOperationsAsync()=>Submit<IReadOnlyList<DiskOperation>>(()=>{
        using var cmd=db.CreateCommand();cmd.CommandText="SELECT json FROM file_journal ORDER BY rowid";using var reader=cmd.ExecuteReader();var list=new List<DiskOperation>();while(reader.Read())list.Add(JsonSerializer.Deserialize<DiskOperation>(reader.GetString(0))??throw new InvalidDataException("Invalid journal"));return list;
    });
    internal Task WriteOperationAsync(DiskOperation operation){
        var json=JsonSerializer.Serialize(operation);if(Encoding.UTF8.GetByteCount(json)>4*1024*1024)throw new InvalidDataException("Journal quota");
        return Submit(()=>{
            using var tx=db.BeginTransaction();using var cmd=db.CreateCommand();cmd.Transaction=tx;
            cmd.CommandText="DELETE FROM file_journal WHERE kind='import' AND state IN ('completed','cancelled','interrupted') AND rowid < COALESCE((SELECT rowid FROM file_journal WHERE kind='import' ORDER BY rowid DESC LIMIT 1 OFFSET 128),0)";cmd.ExecuteNonQuery();
            cmd.CommandText="SELECT COUNT(*) FROM file_journal";if(Convert.ToInt32(cmd.ExecuteScalar())>=1000){cmd.CommandText="SELECT COUNT(*) FROM file_journal WHERE id=$id";cmd.Parameters.AddWithValue("$id",operation.Id.ToString());if(Convert.ToInt32(cmd.ExecuteScalar())==0)throw new InvalidDataException("Too many file operations");cmd.Parameters.Clear();}
            cmd.CommandText="INSERT INTO file_journal VALUES($id,$kind,$state,$json) ON CONFLICT(id) DO UPDATE SET state=$state,json=$json";cmd.Parameters.AddWithValue("$id",operation.Id.ToString());cmd.Parameters.AddWithValue("$kind",operation.Kind);cmd.Parameters.AddWithValue("$state",operation.State);cmd.Parameters.AddWithValue("$json",json);cmd.ExecuteNonQuery();tx.Commit();return true;
        });
    }
}
internal sealed record DiskFile(string Source,string Relative,string Hash,long Bytes,string Backup="");
internal sealed record DiskOperation(Guid Id,string Kind,string State,string Stage,string Destination,DiskFile[] Files,Guid Video=default,string Message="",string Digest="");
internal static class JournalPaths {
    public static bool Inside(string path,string parent)=>string.Equals(path,parent,StringComparison.OrdinalIgnoreCase)||path.StartsWith(Path.TrimEndingDirectorySeparator(parent)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
    public static void CleanStage(string media,DiskOperation operation){
        var expected=Path.Combine(media,".mediahub-"+operation.Kind+"-"+operation.Id.ToString("N")+".partial");
        if(Path.GetFullPath(operation.Stage)!=Path.GetFullPath(expected)||!Directory.Exists(expected))return;
        Downloads.DownloadPaths.CheckLinks(expected);
        var allowed=operation.Files.Select(f=>Path.GetFullPath(Downloads.DownloadPaths.Safe(expected,f.Relative))).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var entries=Directory.EnumerateFileSystemEntries(expected,"*",SearchOption.AllDirectories).ToArray();
        foreach(var entry in entries){Downloads.DownloadPaths.CheckLinks(entry);if(File.Exists(entry)&&!allowed.Contains(Path.GetFullPath(entry)))throw new IOException("Unrecognized staging file preserved");}
        Directory.Delete(expected,true);
    }
}
