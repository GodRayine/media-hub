using System.Text;
using Microsoft.Data.Sqlite;
namespace MediaHub.Infrastructure;
public sealed partial class SqliteProfile {
    const string WorkspaceSchema="""
        CREATE TABLE document_state(id INTEGER PRIMARY KEY CHECK(id=1),json TEXT NOT NULL,revision INTEGER NOT NULL CHECK(revision>0));
        CREATE TABLE peer_state(id INTEGER PRIMARY KEY CHECK(id=1),json TEXT NOT NULL);
        CREATE TABLE sync_operations(id TEXT PRIMARY KEY,dataset TEXT NOT NULL,device TEXT NOT NULL,epoch TEXT NOT NULL,counter INTEGER NOT NULL CHECK(counter>0),entity TEXT NOT NULL,payload_hash TEXT NOT NULL,json TEXT NOT NULL,projected INTEGER NOT NULL DEFAULT 0,created TEXT NOT NULL,UNIQUE(dataset,device,epoch,counter));
        CREATE INDEX sync_operations_actor ON sync_operations(dataset,device,epoch,counter);
        CREATE TABLE sync_frontiers(dataset TEXT NOT NULL,device TEXT NOT NULL,epoch TEXT NOT NULL,contiguous INTEGER NOT NULL CHECK(contiguous>=0),PRIMARY KEY(dataset,device,epoch));
        CREATE TABLE sync_registers(dataset TEXT NOT NULL,entity TEXT NOT NULL,json TEXT NOT NULL,PRIMARY KEY(dataset,entity));
        CREATE TABLE peer_receipts(principal TEXT NOT NULL,id TEXT NOT NULL,kind TEXT NOT NULL,payload_hash TEXT NOT NULL,json TEXT NOT NULL,PRIMARY KEY(principal,id));
        """;
    internal Task<(string? Json,long Version)> ReadDocumentsAsync(CancellationToken ct)=>Submit(()=>{
        using var c=db.CreateCommand();c.CommandText="SELECT json,revision FROM document_state WHERE id=1";using var r=c.ExecuteReader();return r.Read()?((string?)r.GetString(0),r.GetInt64(1)):(null,0L);
    },ct);
    internal Task<long> WriteDocumentsAsync(long expected,string json,CancellationToken ct)=>Submit(()=>{
        if(Encoding.UTF8.GetByteCount(json)>32*1024*1024)throw new InvalidDataException("Document catalog quota");
        using var tx=db.BeginTransaction();var before=Scalar("SELECT json FROM document_state WHERE id=1") as string;
        using var c=db.CreateCommand();c.Transaction=tx;c.CommandText=expected==0?"INSERT INTO document_state VALUES(1,$json,1) ON CONFLICT(id) DO NOTHING":"UPDATE document_state SET json=$json,revision=revision+1 WHERE id=1 AND revision=$expected";c.Parameters.AddWithValue("$json",json);if(expected>0)c.Parameters.AddWithValue("$expected",expected);
        if(c.ExecuteNonQuery()!=1)throw new DocumentConflictException();
        TrackDocumentChanges(tx,before,json);ct.ThrowIfCancellationRequested();tx.Commit();return expected+1;
    },ct);
    partial void TrackDocumentChanges(SqliteTransaction tx,string? before,string after);
}
internal sealed class DocumentConflictException : Exception;
