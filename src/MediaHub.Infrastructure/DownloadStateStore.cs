using System.Text.Json;
namespace MediaHub.Infrastructure;
public sealed partial class SqliteProfile {
    internal Task<string?> ReadDownloadsAsync()=>Submit(()=>{using var cmd=db.CreateCommand();cmd.CommandText="SELECT json FROM download_state WHERE id=1";return cmd.ExecuteScalar() as string;});
    internal Task WriteDownloadsAsync(string json,PeerAccessLease? authorization=null,CancellationToken ct=default){
        if(System.Text.Encoding.UTF8.GetByteCount(json)>4*1024*1024)throw new InvalidDataException("Download state exceeds quota");
        using var doc=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=32});
        return Submit(()=>{using var tx=db.BeginTransaction();if(authorization!=null)ValidatePeerAuthorization(tx,authorization,g=>g.DownloadControl);using var cmd=db.CreateCommand();cmd.Transaction=tx;cmd.CommandText="INSERT INTO download_state VALUES(1,$json) ON CONFLICT(id) DO UPDATE SET json=$json";cmd.Parameters.AddWithValue("$json",json);cmd.ExecuteNonQuery();ct.ThrowIfCancellationRequested();tx.Commit();return true;},ct);
    }
}
