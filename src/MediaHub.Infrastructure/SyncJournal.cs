using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
namespace MediaHub.Infrastructure;

public sealed partial class SqliteProfile {
    sealed record StoredSync(SyncOperation Operation,Guid RelayPeer);
    sealed record RegisterState(Guid[] Heads,Guid Preferred);
    Guid syncDevice,syncEpoch;
    long syncQuota=2L*1024*1024*1024,projectionCursor;
    const long SyncWarning=256L*1024*1024;
    // Must run after platform identity is opened. A fresh epoch on every profile
    // writer start avoids reusing dots after restoring an older database backup.
    public Task ConfigureSyncAsync(Guid device,long quotaBytes=2L*1024*1024*1024,CancellationToken ct=default)=>Submit(()=>{
        if(device==Guid.Empty||quotaBytes<4096||quotaBytes>16L*1024*1024*1024)throw new ArgumentException("Invalid journal configuration");
        if(syncDevice!=Guid.Empty&&syncDevice!=device)throw new InvalidOperationException("Profile identity already configured");
        bool first=syncDevice==Guid.Empty;syncDevice=device;if(syncEpoch==Guid.Empty)syncEpoch=Guid.NewGuid();syncQuota=quotaBytes;
        if(first)try{using var tx=db.BeginTransaction();SeedSync(tx);tx.Commit();}catch{syncDevice=Guid.Empty;syncEpoch=Guid.Empty;throw;}return true;
    },ct);
    void RequireSync(){if(syncDevice==Guid.Empty)throw new InvalidOperationException("Protected device identity is not configured");}
    SqliteCommand SyncCommand(string sql,SqliteTransaction? tx,params (string Name,object Value)[] parameters){var c=db.CreateCommand();c.Transaction=tx;c.CommandText=sql;foreach(var p in parameters)c.Parameters.AddWithValue(p.Name,p.Value);return c;}
    long JournalBytes(SqliteTransaction? tx){using var c=SyncCommand("SELECT COALESCE(SUM(length(CAST(json AS BLOB))),0) FROM sync_operations",tx);return Convert.ToInt64(c.ExecuteScalar());}
    long Frontier(SyncActor actor,SqliteTransaction? tx){using var c=SyncCommand("SELECT contiguous FROM sync_frontiers WHERE dataset=$s AND device=$d AND epoch=$e",tx,("$s",actor.Dataset),("$d",actor.Device.ToString("N")),("$e",actor.Epoch.ToString("N")));var value=c.ExecuteScalar();return value==null?0:Convert.ToInt64(value);}
    SyncFrontier[] Frontiers(string? dataset,SqliteTransaction? tx){
        using var c=SyncCommand("SELECT dataset,device,epoch,contiguous FROM sync_frontiers"+(dataset==null?"":" WHERE dataset=$s")+" ORDER BY dataset,device,epoch",tx);if(dataset!=null)c.Parameters.AddWithValue("$s",dataset);
        using var r=c.ExecuteReader();var list=new List<SyncFrontier>();while(r.Read())if(r.GetInt64(3)>0)list.Add(new(new(Guid.ParseExact(r.GetString(1),"N"),Guid.ParseExact(r.GetString(2),"N"),r.GetString(0)),r.GetInt64(3).ToString(CultureInfo.InvariantCulture)));return list.ToArray();
    }
    SyncOperation? Operation(Guid id,SqliteTransaction? tx){using var c=SyncCommand("SELECT json FROM sync_operations WHERE id=$id",tx,("$id",id.ToString("N")));return c.ExecuteScalar() is string json?JsonSerializer.Deserialize<StoredSync>(json)!.Operation:null;}
    void Advance(SyncActor actor,SqliteTransaction tx){
        long n=Frontier(actor,tx);using(var c=SyncCommand("SELECT counter FROM sync_operations WHERE dataset=$s AND device=$d AND epoch=$e AND counter>$n ORDER BY counter",tx,("$s",actor.Dataset),("$d",actor.Device.ToString("N")),("$e",actor.Epoch.ToString("N")),("$n",n))){using var r=c.ExecuteReader();while(r.Read()){long next=r.GetInt64(0);if(n==long.MaxValue||next!=n+1)break;n=next;}}
        using var save=SyncCommand("INSERT INTO sync_frontiers VALUES($s,$d,$e,$n) ON CONFLICT(dataset,device,epoch) DO UPDATE SET contiguous=$n",tx,("$s",actor.Dataset),("$d",actor.Device.ToString("N")),("$e",actor.Epoch.ToString("N")),("$n",n));save.ExecuteNonQuery();
    }
    bool Insert(SyncOperation op,Guid relay,SqliteTransaction tx,ref long bytes,bool local=false){
        op=SyncWire.Validate(op);string json=SyncWire.Json(op);
        using(var c=SyncCommand("SELECT json FROM sync_operations WHERE id=$id OR (dataset=$s AND device=$d AND epoch=$e AND counter=$n)",tx,("$id",op.Id.ToString("N")),("$s",op.Actor.Dataset),("$d",op.Actor.Device.ToString("N")),("$e",op.Actor.Epoch.ToString("N")),("$n",SyncWire.Counter(op.Counter)))){
            using var r=c.ExecuteReader();int matches=0;while(r.Read()){matches++;if(SyncWire.Json(JsonSerializer.Deserialize<StoredSync>(r.GetString(0))!.Operation)!=json)throw new SyncProtocolException("operation-identity-conflict");}if(matches>0)return false;
        }
        if(!local&&op.Actor.Device==syncDevice)throw new SyncProtocolException("local-actor-forgery");
        string stored=SyncWire.Json(new StoredSync(op,relay));int size=Encoding.UTF8.GetByteCount(stored);if(size>syncQuota-bytes)throw new SyncProtocolException("quota-exceeded");
        using var insert=SyncCommand("INSERT INTO sync_operations(id,dataset,device,epoch,counter,entity,payload_hash,json,projected,created) VALUES($id,$s,$d,$e,$n,$entity,$hash,$json,0,$time)",tx,("$id",op.Id.ToString("N")),("$s",op.Actor.Dataset),("$d",op.Actor.Device.ToString("N")),("$e",op.Actor.Epoch.ToString("N")),("$n",SyncWire.Counter(op.Counter)),("$entity",SyncWire.EntityKey(op)),("$hash",op.PayloadSha256),("$json",stored),("$time",op.CreatedUtc.ToString("O")));insert.ExecuteNonQuery();bytes+=size;return true;
    }
    bool CanProject(SyncOperation op,SqliteTransaction tx){
        foreach(var entry in op.Context){long n=SyncWire.Counter(entry.Counter);if(Frontier(entry.Actor,tx)<n)return false;
            using var c=SyncCommand("SELECT 1 FROM sync_operations WHERE dataset=$s AND device=$d AND epoch=$e AND counter<=$n AND projected=0 LIMIT 1",tx,("$s",entry.Actor.Dataset),("$d",entry.Actor.Device.ToString("N")),("$e",entry.Actor.Epoch.ToString("N")),("$n",n));if(c.ExecuteScalar()!=null)return false;
        }return true;
    }
    RegisterState ReadRegister(string dataset,string entity,SqliteTransaction? tx){using var c=SyncCommand("SELECT json FROM sync_registers WHERE dataset=$s AND entity=$entity",tx,("$s",dataset),("$entity",entity));return c.ExecuteScalar() is string json?JsonSerializer.Deserialize<RegisterState>(json)!:new([],Guid.Empty);}
    void Project(SyncOperation op,SqliteTransaction tx){
        var state=ReadRegister(op.Actor.Dataset,SyncWire.EntityKey(op),tx);var heads=state.Heads.Select(id=>Operation(id,tx)??throw new InvalidDataException("Missing register head")).ToList();
        if(!heads.Any(h=>SyncWire.Observes(h,op))){heads.RemoveAll(h=>SyncWire.Observes(op,h));heads.Add(op);}
        if(heads.Count>256)throw new SyncProtocolException("conflict-heads-quota");
        Guid preferred=heads.Any(h=>h.Id==state.Preferred)?state.Preferred:heads.OrderBy(h=>h.Id).First().Id;
        if(op.Actor.Device==syncDevice&&heads.Any(h=>h.Id==op.Id))preferred=op.Id;
        var next=new RegisterState(heads.Select(h=>h.Id).Order().ToArray(),preferred);
        using(var c=SyncCommand("INSERT INTO sync_registers VALUES($s,$entity,$json) ON CONFLICT(dataset,entity) DO UPDATE SET json=$json",tx,("$s",op.Actor.Dataset),("$entity",SyncWire.EntityKey(op)),("$json",SyncWire.Json(next))))c.ExecuteNonQuery();
        ApplySyncProjection(tx,op,heads,preferred);
        using var mark=SyncCommand("UPDATE sync_operations SET projected=1 WHERE id=$id",tx,("$id",op.Id.ToString("N")));mark.ExecuteNonQuery();
    }
    // A work unit examines <=4096 rows and projects <=256. The cursor wraps so
    // unavailable parents cannot permanently starve later independent changes.
    int Pump(SqliteTransaction tx)=>Pump(tx,out _);
    int Pump(SqliteTransaction tx,out int scanned){
        int projected=0;scanned=0;bool wrapped=false;
        while(scanned<4096&&projected<256){
            var pending=new List<(long Row,SyncOperation Op)>();using(var c=SyncCommand("SELECT rowid,json FROM sync_operations WHERE projected=0 AND rowid>$after ORDER BY rowid LIMIT 256",tx,("$after",projectionCursor))){using var r=c.ExecuteReader();while(r.Read())pending.Add((r.GetInt64(0),JsonSerializer.Deserialize<StoredSync>(r.GetString(1))!.Operation));}
            if(pending.Count==0){if(wrapped)break;wrapped=true;projectionCursor=0;continue;}
            bool progress=false;foreach(var row in pending){projectionCursor=row.Row;scanned++;if(CanProject(row.Op,tx)){Project(row.Op,tx);projected++;progress=true;if(projected==256)break;}}
            if(progress){projectionCursor=0;wrapped=false;}
        }return projected;
    }
    SyncImport ImportResult(int added,int projected,long bytes,SqliteTransaction tx){using var c=SyncCommand("SELECT count(*) FROM sync_operations WHERE projected=0",tx);return new(Frontiers(null,tx),added,projected,Convert.ToInt32(c.ExecuteScalar()),bytes>=SyncWarning);}
    public Task<SyncImport> ImportSyncAsync(Guid authenticatedRelay,IReadOnlySet<string> allowedDatasets,IReadOnlyList<SyncOperation> operations,CancellationToken ct=default)=>ImportSyncAsync(authenticatedRelay,allowedDatasets,operations,null,ct);
    internal Task<SyncImport> ImportSyncAsync(Guid authenticatedRelay,IReadOnlySet<string> allowedDatasets,IReadOnlyList<SyncOperation> operations,PeerAccessLease? authorization,CancellationToken ct)=>Submit(()=>{
        RequireSync();if(authenticatedRelay==Guid.Empty||operations.Count>256)throw new SyncProtocolException("invalid-page");
        int size=2;var values=new List<SyncOperation>();foreach(var op in operations){if(!allowedDatasets.Contains(op.Actor.Dataset))throw new SyncProtocolException("grant-denied");var normalized=SyncWire.Validate(op);size=checked(size+Encoding.UTF8.GetByteCount(SyncWire.Json(normalized))+1);if(size>SyncWire.MaxPage)throw new SyncProtocolException("page-quota");ValidateSyncPayload(normalized);values.Add(normalized);}
        using var tx=db.BeginTransaction();if(authorization!=null)ValidatePeerAuthorization(tx,authorization,g=>values.All(o=>g.WriteDatasets.Contains(o.Actor.Dataset)));long bytes=JournalBytes(tx);int added=0;foreach(var op in values)if(Insert(op,authenticatedRelay,tx,ref bytes))added++;
        foreach(var actor in values.Select(o=>o.Actor).Distinct())Advance(actor,tx);int projected=Pump(tx);var result=ImportResult(added,projected,bytes,tx);ct.ThrowIfCancellationRequested();tx.Commit();return result;
    },ct);
    SyncOperation Publish(SqliteTransaction tx,string dataset,string kind,string entity,JsonElement payload){
        RequireSync();var actor=new SyncActor(syncDevice,syncEpoch,dataset);SyncWire.Actor(actor);long previous=Frontier(actor,tx);if(previous==long.MaxValue)throw new SyncProtocolException("counter-exhausted");
        var observed=new List<SyncFrontier>();foreach(var entry in Frontiers(dataset,tx)){
            long n=SyncWire.Counter(entry.Counter);using var c=SyncCommand("SELECT MIN(counter) FROM sync_operations WHERE dataset=$s AND device=$d AND epoch=$e AND projected=0 AND counter<=$n",tx,("$s",dataset),("$d",entry.Actor.Device.ToString("N")),("$e",entry.Actor.Epoch.ToString("N")),("$n",n));var pending=c.ExecuteScalar();if(pending is not null and not DBNull)n=Convert.ToInt64(pending)-1;if(n>0)observed.Add(entry with{Counter=n.ToString(CultureInfo.InvariantCulture)});
        }
        var op=SyncWire.Validate(new(Guid.NewGuid(),actor,(previous+1).ToString(CultureInfo.InvariantCulture),kind,entity,observed.ToArray(),payload,SyncWire.Hash(SyncWire.Canonical(payload)),DateTimeOffset.UtcNow));ValidateSyncPayload(op);
        long bytes=JournalBytes(tx);Insert(op,syncDevice,tx,ref bytes,true);Advance(actor,tx);
        // Local edits cannot depend on a durable-but-unprojected remote parent.
        if(!CanProject(op,tx))throw new SyncProtocolException("sync-pending-context");Project(op,tx);return op;
    }
    public Task<SyncOperation> PublishSyncAsync(string dataset,string kind,string entity,JsonElement payload,CancellationToken ct=default)=>Submit(()=>{using var tx=db.BeginTransaction();var op=Publish(tx,dataset,kind,entity,payload);ct.ThrowIfCancellationRequested();tx.Commit();return op;},ct);
    public Task<SyncImport> PumpSyncAsync(CancellationToken ct=default)=>Submit(()=>{RequireSync();using var tx=db.BeginTransaction();int projected=Pump(tx);var result=ImportResult(0,projected,JournalBytes(tx),tx);ct.ThrowIfCancellationRequested();tx.Commit();return result;},ct);
    public Task<SyncPage> ReadSyncPageAsync(string dataset,long after=0,int limit=256,CancellationToken ct=default)=>Submit(()=>{
        if(!SyncWire.Datasets.Contains(dataset)||after<0||limit is <1 or >256)throw new SyncProtocolException("invalid-cursor");
        var values=new List<SyncOperation>();long cursor=after;int bytes=2;bool more=false;
        using var c=SyncCommand("SELECT rowid,json FROM sync_operations WHERE dataset=$s AND rowid>$after ORDER BY rowid LIMIT $limit",null,("$s",dataset),("$after",after),("$limit",limit+1));using var r=c.ExecuteReader();
        while(r.Read()){var op=JsonSerializer.Deserialize<StoredSync>(r.GetString(1))!.Operation;int next=Encoding.UTF8.GetByteCount(SyncWire.Json(op))+1;if(values.Count==limit||bytes+next>SyncWire.MaxPage-4096){more=true;break;}values.Add(op);bytes+=next;cursor=r.GetInt64(0);}return new SyncPage(values.ToArray(),cursor,more);
    },ct);
    public Task<SyncRegister[]> ReadSyncRegistersAsync(string dataset,CancellationToken ct=default)=>Submit(()=>{
        if(!SyncWire.Datasets.Contains(dataset))throw new SyncProtocolException("invalid-dataset");var states=new List<(string Entity,RegisterState State)>();using(var c=SyncCommand("SELECT entity,json FROM sync_registers WHERE dataset=$s ORDER BY entity",null,("$s",dataset))){using var r=c.ExecuteReader();while(r.Read())states.Add((r.GetString(0),JsonSerializer.Deserialize<RegisterState>(r.GetString(1))!));}
        return states.Select(s=>{int colon=s.Entity.IndexOf(':');return new SyncRegister(dataset,s.Entity[..colon],s.Entity[(colon+1)..],s.State.Heads.Select(id=>Operation(id,null)!).ToArray(),s.State.Preferred);}).ToArray();
    },ct);
    public Task<SyncJournalInfo> SyncInfoAsync(CancellationToken ct=default)=>Submit(()=>{using var c=SyncCommand("SELECT count(*),COALESCE(SUM(CASE WHEN projected=0 THEN 1 ELSE 0 END),0) FROM sync_operations",null);using var r=c.ExecuteReader();r.Read();int count=r.GetInt32(0),pending=r.GetInt32(1);r.Close();long bytes=JournalBytes(null);return new SyncJournalInfo(bytes,count,pending,bytes>=SyncWarning,syncEpoch);},ct);
    partial void ValidateSyncPayload(SyncOperation op);
    partial void ApplySyncProjection(SqliteTransaction tx,SyncOperation op,IReadOnlyList<SyncOperation> heads,Guid preferred);
    partial void SeedSync(SqliteTransaction tx);
}
