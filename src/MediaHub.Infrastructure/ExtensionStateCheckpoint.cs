using System.Text;
using System.Text.Json;

namespace MediaHub.Infrastructure;

public sealed partial class SqliteProfile {
    static void CheckExtensionOwner(string owner){if(owner=="host"||!System.Text.RegularExpressions.Regex.IsMatch(owner,@"^[a-z][a-z0-9]*(?:[.-][a-z0-9]+)+$"))throw new ArgumentException("Extension owner required");}
    public Task<byte[]> ExportExtensionStateAsync(string owner,CancellationToken ct=default){
        CheckExtensionOwner(owner);return Submit(()=>{
            var values=new Dictionary<string,string>(StringComparer.Ordinal);using var command=db.CreateCommand();command.CommandText="SELECT key,json FROM settings WHERE owner=$owner ORDER BY key";command.Parameters.AddWithValue("$owner",owner);using var reader=command.ExecuteReader();int bytes=0;
            while(reader.Read()){string key=reader.GetString(0),json=reader.GetString(1);bytes+=Encoding.UTF8.GetByteCount(key)+Encoding.UTF8.GetByteCount(json);if(values.Count>=256||bytes>4*1024*1024)throw new InvalidDataException("Extension state snapshot quota");values.Add(key,json);}return JsonSerializer.SerializeToUtf8Bytes(values);
        },ct);
    }
    public Task RestoreExtensionStateAsync(string owner,byte[] snapshot,CancellationToken ct=default){
        CheckExtensionOwner(owner);if(snapshot.Length>4*1024*1024)throw new InvalidDataException("Extension snapshot too large");
        using(var document=JsonDocument.Parse(snapshot,new JsonDocumentOptions{MaxDepth=4})){var keys=new HashSet<string>();foreach(var p in document.RootElement.EnumerateObject())if(!keys.Add(p.Name))throw new InvalidDataException("Duplicate extension state key");}
        var values=JsonSerializer.Deserialize<Dictionary<string,string>>(snapshot)??throw new InvalidDataException("Invalid extension state snapshot");if(values.Count>256)throw new InvalidDataException("Extension state key quota");foreach(var pair in values){ValidateKey(pair.Key);ValidateJson(pair.Value);}
        return Submit(()=>{
            using var tx=db.BeginTransaction();using var command=db.CreateCommand();command.Transaction=tx;command.CommandText="DELETE FROM settings WHERE owner=$owner";command.Parameters.AddWithValue("$owner",owner);command.ExecuteNonQuery();
            foreach(var pair in values){command.Parameters.Clear();command.CommandText="INSERT INTO settings(owner,key,json,revision) VALUES($owner,$key,$json,1)";command.Parameters.AddWithValue("$owner",owner);command.Parameters.AddWithValue("$key",pair.Key);command.Parameters.AddWithValue("$json",pair.Value);command.ExecuteNonQuery();}ct.ThrowIfCancellationRequested();tx.Commit();return true;
        },ct);
    }
}
