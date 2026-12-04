using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
namespace MediaHub.Infrastructure;

public sealed record SyncSnapshotManifest(Guid Generation,string Dataset,string Operations,string Sha256,string StateSha256,SyncFrontier[] Frontier);

// Host-owned staging, never an extension-supplied path. The destination profile
// is untouched until the complete snapshot has passed manifest validation.
public sealed class SyncSnapshot : IAsyncDisposable {
    internal readonly SqliteProfile Profile;
    readonly bool incoming;
    readonly Guid relay;
    readonly IReadOnlySet<string> allowed;
    readonly SemaphoreSlim stagingGate=new(1,1);
    bool sealedStage;
    public SyncSnapshotManifest Manifest {get;}
    internal SyncSnapshot(SqliteProfile profile,SyncSnapshotManifest manifest,bool incoming=false,Guid relay=default,IReadOnlySet<string>? allowed=null){Profile=profile;Manifest=manifest with{Frontier=manifest.Frontier.ToArray()};this.incoming=incoming;this.relay=relay;this.allowed=allowed??new HashSet<string>();}
    public Task<SyncPage> ReadAsync(long after=0,int limit=256,CancellationToken ct=default)=>Profile.ReadSyncPageAsync(Manifest.Dataset,after,limit,ct);
    public async Task<SyncImport> AddAsync(IReadOnlyList<SyncOperation> page,CancellationToken ct=default){
        await stagingGate.WaitAsync(ct);try{if(!incoming||sealedStage)throw new InvalidOperationException("Snapshot is immutable");if(page.Any(o=>o.Actor.Dataset!=Manifest.Dataset))throw new SyncProtocolException("snapshot-dataset-mismatch");return await Profile.ImportSyncAsync(relay,allowed,page,ct);}finally{stagingGate.Release();}
    }
    internal async Task ValidateAsync(CancellationToken ct){
        await stagingGate.WaitAsync(ct);try{
            if(!incoming)throw new InvalidOperationException("Select an incoming snapshot");if(sealedStage)return;await Profile.DrainSyncAsync(ct);var actual=await Profile.SnapshotManifestAsync(Manifest.Dataset,Manifest.Generation,ct);
            if(actual.Operations!=Manifest.Operations||actual.Sha256!=Manifest.Sha256||actual.StateSha256!=Manifest.StateSha256||SyncWire.Json(actual.Frontier)!=SyncWire.Json(Manifest.Frontier))throw new SyncProtocolException("snapshot-manifest-mismatch");sealedStage=true;
        }finally{stagingGate.Release();}
    }
    public async ValueTask DisposeAsync(){
        await Profile.DisposeAsync();
        // These profiles are created exclusively by the two factories below.
        // Never accept a peer-supplied path, and never follow a replaced link.
        RemoveOwnedDirectory(Profile.DirectoryPath);
    }
    internal static void RemoveOwnedDirectory(string path){
        var parent=Directory.GetParent(path);
        if(parent?.Name is not ("snapshots" or "staging")||parent.Parent?.Name!="sync"||!Guid.TryParseExact(Path.GetFileName(path),"N",out _))return;
        try{if(Directory.Exists(path)&&!new DirectoryInfo(path).Attributes.HasFlag(FileAttributes.ReparsePoint)&&!parent.Attributes.HasFlag(FileAttributes.ReparsePoint)&&!parent.Parent.Attributes.HasFlag(FileAttributes.ReparsePoint))Directory.Delete(path,true);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
}

public sealed partial class SqliteProfile {
    public Task<SyncSnapshot> CreateSyncSnapshotAsync(string dataset,CancellationToken ct=default)=>Submit(()=>{
        RequireSync();if(!SyncWire.Datasets.Contains(dataset))throw new SyncProtocolException("invalid-dataset");ct.ThrowIfCancellationRequested();
        var drive=new DriveInfo(Path.GetPathRoot(DirectoryPath)!);long required=checked(new System.IO.FileInfo(Path.Combine(DirectoryPath,"profile.db")).Length+16L*1024*1024);
        if(drive.IsReady&&drive.AvailableFreeSpace<required)throw new SyncProtocolException("insufficient-space");
        var generation=Guid.NewGuid();var directory=Path.Combine(DirectoryPath,"sync","snapshots",generation.ToString("N"));Directory.CreateDirectory(directory);
        try{
        var path=Path.Combine(directory,"profile.db");using(var target=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=path,Pooling=false}.ToString())){target.Open();db.BackupDatabase(target);}ct.ThrowIfCancellationRequested();
        // Backup contains local settings as well, but no bytes except the chosen
        // dataset can leave through SyncSnapshot.ReadAsync/Manifest.
        var frozen=new SqliteProfile(directory);try{var manifest=frozen.SnapshotManifestAsync(dataset,generation,ct).GetAwaiter().GetResult();return new SyncSnapshot(frozen,manifest);}catch{frozen.DisposeAsync().AsTask().GetAwaiter().GetResult();throw;}
        }catch{SyncSnapshot.RemoveOwnedDirectory(directory);throw;}
    },ct);
    public async Task<SyncSnapshot> StageSyncSnapshotAsync(SyncSnapshotManifest manifest,Guid authenticatedRelay,IReadOnlySet<string> allowedDatasets,CancellationToken ct=default){
        if(manifest.Generation==Guid.Empty||!SyncWire.Datasets.Contains(manifest.Dataset)||!allowedDatasets.Contains(manifest.Dataset)||authenticatedRelay==Guid.Empty||!IsHash(manifest.Sha256)||!IsHash(manifest.StateSha256)||manifest.Frontier==null||manifest.Frontier.Length>4096)throw new SyncProtocolException("invalid-snapshot-manifest");
        SyncWire.Counter(manifest.Operations,true);var actors=new HashSet<string>();foreach(var entry in manifest.Frontier){SyncWire.Actor(entry.Actor);SyncWire.Counter(entry.Counter);if(entry.Actor.Dataset!=manifest.Dataset||!actors.Add(SyncWire.ActorKey(entry.Actor)))throw new SyncProtocolException("invalid-snapshot-frontier");}
        var directory=Path.Combine(DirectoryPath,"sync","staging",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(directory);var staging=new SqliteProfile(directory);
        try{await staging.ConfigureSyncAsync(Guid.NewGuid(),syncQuota,ct);await File.WriteAllTextAsync(Path.Combine(directory,"manifest.json"),SyncWire.Json(manifest),ct);return new(staging,manifest,true,authenticatedRelay,allowedDatasets.ToHashSet(StringComparer.Ordinal));}
        catch{await staging.DisposeAsync();SyncSnapshot.RemoveOwnedDirectory(directory);throw;}
    }
    internal Task DrainSyncAsync(CancellationToken ct)=>Submit(()=>{
        using var tx=db.BeginTransaction();DrainProjection(tx,ct);ct.ThrowIfCancellationRequested();tx.Commit();return true;
    },ct);
    int DrainProjection(SqliteTransaction tx,CancellationToken ct){
        int total=0;long noProgress=0;
        while(true){ct.ThrowIfCancellationRequested();using var count=SyncCommand("SELECT count(*) FROM sync_operations WHERE projected=0",tx);long pending=Convert.ToInt64(count.ExecuteScalar());if(pending==0)break;
            int projected=Pump(tx,out int scanned);total+=projected;if(projected>0)noProgress=0;else noProgress+=scanned;
            if(scanned==0||noProgress>=pending)break;
        }return total;
    }
    internal Task<SyncSnapshotManifest> SnapshotManifestAsync(string dataset,Guid generation,CancellationToken ct)=>Submit(()=>{
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);long count=0;
        using(var c=SyncCommand("SELECT json FROM sync_operations WHERE dataset=$s ORDER BY rowid",null,("$s",dataset))){using var r=c.ExecuteReader();while(r.Read()){ct.ThrowIfCancellationRequested();var op=JsonSerializer.Deserialize<StoredSync>(r.GetString(0))!.Operation;var bytes=Encoding.UTF8.GetBytes(SyncWire.Json(op));hash.AppendData(bytes);hash.AppendData(new byte[]{10});count++;}}
        using var state=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using(var c=SyncCommand("SELECT entity,json FROM sync_registers WHERE dataset=$s ORDER BY entity",null,("$s",dataset))){using var r=c.ExecuteReader();while(r.Read()){var register=JsonSerializer.Deserialize<RegisterState>(r.GetString(1))!;state.AppendData(Encoding.UTF8.GetBytes(SyncWire.Json(new{Entity=r.GetString(0),Heads=register.Heads.Order().ToArray()})));state.AppendData(new byte[]{10});}}
        return new SyncSnapshotManifest(generation,dataset,count.ToString(System.Globalization.CultureInfo.InvariantCulture),Convert.ToHexString(hash.GetHashAndReset()),Convert.ToHexString(state.GetHashAndReset()),Frontiers(dataset,null));
    },ct);
    public Task<SyncImport> CommitSyncSnapshotAsync(SyncSnapshot snapshot,Guid authenticatedRelay,IReadOnlySet<string> allowedDatasets,CancellationToken ct=default)=>CommitSyncSnapshotAsync(snapshot,authenticatedRelay,allowedDatasets,null,ct);
    internal async Task<SyncImport> CommitSyncSnapshotAsync(SyncSnapshot snapshot,Guid authenticatedRelay,IReadOnlySet<string> allowedDatasets,PeerAccessLease? authorization,CancellationToken ct){
        if(authenticatedRelay==Guid.Empty||!allowedDatasets.Contains(snapshot.Manifest.Dataset))throw new SyncProtocolException("grant-denied");await snapshot.ValidateAsync(ct);
        return await Submit(()=>{
            RequireSync();using var tx=db.BeginTransaction();if(authorization!=null)ValidatePeerAuthorization(tx,authorization,g=>g.WriteDatasets.Contains(snapshot.Manifest.Dataset));long bytes=JournalBytes(tx);int added=0;long cursor=0;var actors=new HashSet<SyncActor>();
            do{ct.ThrowIfCancellationRequested();var page=snapshot.ReadAsync(cursor,256,ct).GetAwaiter().GetResult();foreach(var op in page.Operations){if(op.Actor.Dataset!=snapshot.Manifest.Dataset)throw new SyncProtocolException("snapshot-dataset-mismatch");ValidateSyncPayload(op);if(Insert(op,authenticatedRelay,tx,ref bytes))added++;actors.Add(op.Actor);}cursor=page.After;if(!page.More)break;}while(true);
            foreach(var actor in actors)Advance(actor,tx);int projected=DrainProjection(tx,ct);var result=ImportResult(added,projected,bytes,tx);ct.ThrowIfCancellationRequested();tx.Commit();return result;
        },ct);
    }
}
