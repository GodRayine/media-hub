using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using MediaHub.Application.Contracts;
using Microsoft.Data.Sqlite;
namespace MediaHub.Infrastructure;

public sealed record Diagnostic(long Sequence,string Time,string Code,string Correlation,string ExceptionType);
internal sealed record SchemaMigration(int Version,string Sql);

// Local profile only. One bounded writer queue owns the connection after startup.
public sealed partial class SqliteProfile : IAsyncDisposable {
    const int ApplicationId=1296586050;
    public const int SchemaVersion=4;
    readonly FileStream lease;
    readonly FileStream maintenance;
    readonly SqliteConnection db;
    readonly Channel<Action> queue=Channel.CreateBounded<Action>(new BoundedChannelOptions(256){SingleReader=true,FullMode=BoundedChannelFullMode.Wait});
    readonly Task writer;
    readonly object disposeGate=new();
    Task? disposeTask;
    public string DirectoryPath { get; }
    public bool RecoveredUncleanShutdown { get; }
    public bool RecoveredProfileRestore {get;}
    internal static readonly SchemaMigration[] Migrations=[new(1,"CREATE TABLE settings(owner TEXT NOT NULL,key TEXT NOT NULL,json TEXT NOT NULL,revision INTEGER NOT NULL CHECK(revision>0),PRIMARY KEY(owner,key)); CREATE TABLE diagnostics(seq INTEGER PRIMARY KEY,time TEXT NOT NULL,code TEXT NOT NULL,correlation TEXT NOT NULL,exception_type TEXT NOT NULL); CREATE TABLE host_state(key TEXT PRIMARY KEY,value TEXT NOT NULL); PRAGMA application_id=1296586050;"),new(2,"CREATE TABLE download_state(id INTEGER PRIMARY KEY CHECK(id=1),json TEXT NOT NULL);"),new(3,"CREATE TABLE library_state(id INTEGER PRIMARY KEY CHECK(id=1),json TEXT NOT NULL); CREATE TABLE file_journal(id TEXT PRIMARY KEY,kind TEXT NOT NULL,state TEXT NOT NULL,json TEXT NOT NULL);"),new(4,WorkspaceSchema)];
    public SqliteProfile(string directory):this(directory,Migrations){}
    internal SqliteProfile(string directory,IReadOnlyList<SchemaMigration> migrations){
        DirectoryPath=Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        string parent=Path.GetDirectoryName(DirectoryPath)??throw new ArgumentException("Use a dedicated profile directory");
        Directory.CreateDirectory(parent);
        // Outside the replaceable directory: backup/restore and a new host cannot
        // race while an offline restore atomically switches profile directories.
        maintenance=ProfileRecovery.MaintenanceLease(DirectoryPath);
        try{RecoveredProfileRestore=ProfileRecovery.RecoverInterrupted(DirectoryPath);Directory.CreateDirectory(DirectoryPath);lease=new FileStream(Path.Combine(DirectoryPath,"profile.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);}
        catch{maintenance.Dispose();throw;}
        db=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=Path.Combine(DirectoryPath,"profile.db"),Mode=SqliteOpenMode.ReadWriteCreate,Pooling=false,DefaultTimeout=2}.ToString());
        try{
            db.Open();
            var version=Convert.ToInt32(Scalar("PRAGMA user_version"));var app=Convert.ToInt32(Scalar("PRAGMA application_id"));
            if(migrations.Count==0||!migrations.Select(m=>m.Version).SequenceEqual(Enumerable.Range(1,migrations.Count)))throw new InvalidDataException("Invalid migration sequence");
            if(version>migrations.Count||version<0)throw new InvalidDataException("Profile schema is newer than this application");
            if(app!=0&&app!=ApplicationId)throw new InvalidDataException("Foreign database application ID");
            if(!string.Equals(Convert.ToString(Scalar("PRAGMA quick_check")),"ok",StringComparison.Ordinal))throw new InvalidDataException("Profile integrity check failed");
            if(version==0){
                if(Convert.ToInt64(Scalar("SELECT count(*) FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%'"))!=0)throw new InvalidDataException("Unrecognized database schema preserved");
            }else if(app!=ApplicationId)throw new InvalidDataException("Missing profile application ID");
            if(version<migrations.Count){
                if(version>0){
                    var backups=Path.Combine(DirectoryPath,"backups");Directory.CreateDirectory(backups);
                    using var copy=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=Path.Combine(backups,"before-migration-v"+version+"-"+Guid.NewGuid().ToString("N")+".db"),Pooling=false}.ToString());copy.Open();db.BackupDatabase(copy);
                }
                using var tx=db.BeginTransaction();
                foreach(var migration in migrations.Where(m=>m.Version>version)){Execute(migration.Sql,tx);Execute("PRAGMA user_version="+migration.Version,tx);}
                tx.Commit();
            }
            Execute("PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON; PRAGMA synchronous=FULL; PRAGMA busy_timeout=2000;");
            RecoveredUncleanShutdown=Convert.ToString(Scalar("SELECT value FROM host_state WHERE key='clean_shutdown'"))=="0";
            Execute("INSERT INTO host_state VALUES('clean_shutdown','0') ON CONFLICT(key) DO UPDATE SET value='0'");
            writer=Task.Run(async()=>{await foreach(var action in queue.Reader.ReadAllAsync())action();});
        }catch{db.Dispose();lease.Dispose();maintenance.Dispose();throw;}
    }
    object? Scalar(string sql){using var command=db.CreateCommand();command.CommandText=sql;return command.ExecuteScalar();}
    void Execute(string sql,SqliteTransaction? transaction=null){using var command=db.CreateCommand();command.CommandText=sql;command.Transaction=transaction;command.ExecuteNonQuery();}
    Task<T> Submit<T>(Func<T> action,CancellationToken cancellation=default){
        cancellation.ThrowIfCancellationRequested();var completion=new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        if(!queue.Writer.TryWrite(()=>{try{cancellation.ThrowIfCancellationRequested();completion.TrySetResult(action());}catch(OperationCanceledException){completion.TrySetCanceled(cancellation);}catch(Exception e){completion.TrySetException(e);}}))
            throw new InvalidOperationException("Profile is stopping or its work queue is full");
        return completion.Task;
    }
    static void ValidateKey(string value){if(string.IsNullOrWhiteSpace(value)||value.Length>128||value.Any(char.IsControl))throw new ArgumentException("Invalid settings key");}
    static void ValidateJson(string json){
        if(Encoding.UTF8.GetByteCount(json)>65536)throw new InvalidDataException("Settings payload exceeds64KiB");
        using var doc=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=32});
        void Visit(JsonElement node){
            if(node.ValueKind==JsonValueKind.Object){var keys=new HashSet<string>(StringComparer.Ordinal);foreach(var p in node.EnumerateObject()){if(!keys.Add(p.Name))throw new InvalidDataException("Duplicate settings key");Visit(p.Value);}}
            else if(node.ValueKind==JsonValueKind.Array)foreach(var item in node.EnumerateArray())Visit(item);
        }
        Visit(doc.RootElement);
    }
    public Task<string?> ReadAsync(string owner,string key,CancellationToken cancellation=default){
        ValidateKey(owner);ValidateKey(key);return Submit(()=>{
            using var command=db.CreateCommand();command.CommandText="SELECT json FROM settings WHERE owner=$owner AND key=$key";
            command.Parameters.AddWithValue("$owner",owner);command.Parameters.AddWithValue("$key",key);return command.ExecuteScalar() as string;
        },cancellation);
    }
    public Task WriteAsync(string owner,string key,string json,CancellationToken cancellation=default){
        ValidateKey(owner);ValidateKey(key);ValidateJson(json);return Submit(()=>{
            using var tx=db.BeginTransaction();string? before;using(var read=db.CreateCommand()){read.Transaction=tx;read.CommandText="SELECT json FROM settings WHERE owner=$owner AND key=$key";read.Parameters.AddWithValue("$owner",owner);read.Parameters.AddWithValue("$key",key);before=read.ExecuteScalar() as string;}
            using var command=db.CreateCommand();command.Transaction=tx;
            command.CommandText="INSERT INTO settings VALUES($owner,$key,$json,1) ON CONFLICT(owner,key) DO UPDATE SET json=$json,revision=revision+1";
            command.Parameters.AddWithValue("$owner",owner);command.Parameters.AddWithValue("$key",key);command.Parameters.AddWithValue("$json",json);
            command.ExecuteNonQuery();TrackPortableSetting(tx,owner,key,before,json);cancellation.ThrowIfCancellationRequested();tx.Commit();return true;
        },cancellation);
    }
    public IExtensionState ForExtension(string owner){
        if(!System.Text.RegularExpressions.Regex.IsMatch(owner,@"^[a-z][a-z0-9]*(?:[.-][a-z0-9]+)+$"))throw new ArgumentException("Invalid extension owner");
        return new ExtensionState(this,owner);
    }
    sealed class ExtensionState(SqliteProfile profile,string owner):IExtensionState {
        public async ValueTask<string?> ReadAsync(string key,CancellationToken cancellation=default)=>await profile.ReadAsync(owner,key,cancellation);
        public async ValueTask WriteAsync(string key,string json,CancellationToken cancellation=default)=>await profile.WriteAsync(owner,key,json,cancellation);
    }
    public Task<string> RecordAsync(string code,Exception? error=null){
        if(!System.Text.RegularExpressions.Regex.IsMatch(code,@"^[a-z0-9.-]{1,64}$"))throw new ArgumentException("Invalid diagnostic code");
        var correlation=Guid.NewGuid().ToString("N");return Submit(()=>{
            using var tx=db.BeginTransaction();using var command=db.CreateCommand();command.Transaction=tx;
            command.CommandText="INSERT INTO diagnostics(time,code,correlation,exception_type) VALUES($time,$code,$id,$type)";
            command.Parameters.AddWithValue("$time",DateTimeOffset.UtcNow.ToString("O"));command.Parameters.AddWithValue("$code",code);
            command.Parameters.AddWithValue("$id",correlation);command.Parameters.AddWithValue("$type",error?.GetType().Name??"");command.ExecuteNonQuery();
            Execute("DELETE FROM diagnostics WHERE seq<=(SELECT COALESCE(MAX(seq),0)-1000 FROM diagnostics)",tx);tx.Commit();return correlation;
        });
    }
    public Task<IReadOnlyList<Diagnostic>> DiagnosticsAsync()=>Submit<IReadOnlyList<Diagnostic>>(()=>{
        using var command=db.CreateCommand();command.CommandText="SELECT seq,time,code,correlation,exception_type FROM diagnostics ORDER BY seq DESC LIMIT 20";
        using var reader=command.ExecuteReader();var rows=new List<Diagnostic>();while(reader.Read())rows.Add(new(reader.GetInt64(0),reader.GetString(1),reader.GetString(2),reader.GetString(3),reader.GetString(4)));return rows;
    });
    public Task<string> BackupAsync()=>Submit(()=>{
        var directory=Path.Combine(DirectoryPath,"backups");Directory.CreateDirectory(directory);
        var path=Path.Combine(directory,"profile-"+DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N")+".db");
        using var backup=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=path,Pooling=false}.ToString());backup.Open();db.BackupDatabase(backup);return path;
    });
    public Task FlushAsync()=>Submit(()=>true);
    public ValueTask DisposeAsync(){lock(disposeGate)return new(disposeTask??=StopAsync());}
    async Task StopAsync(){
        queue.Writer.TryComplete();await writer;
        try{Execute("INSERT INTO host_state VALUES('clean_shutdown','1') ON CONFLICT(key) DO UPDATE SET value='1'; PRAGMA wal_checkpoint(TRUNCATE);");}
        finally{db.Dispose();lease.Dispose();maintenance.Dispose();}
    }
}
