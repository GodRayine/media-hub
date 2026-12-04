using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure;

static partial class DocumentScenarios {
    static readonly HashSet<string> AllDatasets=["progress","documents","settings","sources"];
    static async Task Denied(Func<Task> work,string code){try{await work();}catch(SyncProtocolException e)when(e.Code==code){return;}throw new InvalidOperationException("Expected denial "+code);}
    static JsonElement Json<T>(T value)=>JsonSerializer.SerializeToElement(value);
    static async Task<SyncOperation[]> Ops(SqliteProfile profile,string dataset){var result=new List<SyncOperation>();long cursor=0;do{var page=await profile.ReadSyncPageAsync(dataset,cursor);result.AddRange(page.Operations);cursor=page.After;if(!page.More)break;}while(true);return result.ToArray();}
    static async Task Relay(SqliteProfile from,Guid principal,SqliteProfile to,string dataset){long cursor=0;do{var page=await from.ReadSyncPageAsync(dataset,cursor);await to.ImportSyncAsync(principal,AllDatasets,page.Operations);cursor=page.After;if(!page.More)break;}while(true);}
    static JsonElement Progress(long position)=>Json(new SqliteProfile.PortableProgress(position.ToString(),"1000",false));
    static async Task<object> Journal(string work){
        var aId=Guid.NewGuid();var bId=Guid.NewGuid();var cId=Guid.NewGuid();var aPath=Path.Combine(work,"A");
        await using var a=new SqliteProfile(aPath);await using var b=new SqliteProfile(Path.Combine(work,"B"));await using var c=new SqliteProfile(Path.Combine(work,"C"));
        await a.ConfigureSyncAsync(aId);await b.ConfigureSyncAsync(bId);await c.ConfigureSyncAsync(cId);
        var one=await a.PublishSyncAsync("settings","theme","app",Json("dark"));var two=await a.PublishSyncAsync("settings","theme","app",Json("light"));var three=await a.PublishSyncAsync("settings","theme","app",Json("system"));
        var holes=await b.ImportSyncAsync(aId,AllDatasets,[two,three]);Require(!holes.Ack.Any(f=>f.Actor==one.Actor)&&holes.Pending==2&&(await b.ReadSyncRegistersAsync("settings")).Length==0,"Hole does not ACK or project");
        var filled=await b.ImportSyncAsync(aId,AllDatasets,[one]);Require(filled.Ack.Single(f=>f.Actor==one.Actor).Counter=="3"&&filled.Pending==0&&(await b.ReadSyncRegistersAsync("settings")).Single().Heads.Single().Id==three.Id,"Contiguous causal projection");
        Require((await b.ImportSyncAsync(aId,AllDatasets,[one,two,three])).Added==0,"Exact replay idempotent");
        var tampered=one with{CreatedUtc=one.CreatedUtc.AddSeconds(1)};await Denied(async()=>{await b.ImportSyncAsync(aId,AllDatasets,[tampered]);},"operation-identity-conflict");
        await Denied(async()=>{await b.ImportSyncAsync(aId,new HashSet<string>{"progress"},[one]);},"grant-denied");
        var forged=one with{Id=Guid.NewGuid(),Actor=new(bId,Guid.NewGuid(),"settings")};await Denied(async()=>{await b.ImportSyncAsync(aId,AllDatasets,[forged]);},"local-actor-forgery");
        await a.PublishSyncAsync("settings","theme","app",Json("light"));await b.PublishSyncAsync("settings","theme","app",Json("dark"));
        await Relay(a,aId,b,"settings");await Relay(b,bId,a,"settings");Require((await a.ReadSyncRegistersAsync("settings")).Single().Heads.Length==2&&(await b.ReadSyncRegistersAsync("settings")).Single().Heads.Length==2,"Concurrent settings heads retained");
        await a.PublishSyncAsync("settings","theme","app",Json("dark"));await Relay(a,aId,b,"settings");Require((await b.ReadSyncRegistersAsync("settings")).Single().Heads.Single().Payload.GetString()=="dark","Explicit causal resolution");
        string hash=Hash(Encoding.UTF8.GetBytes("Own legal video identity"));await a.PublishSyncAsync("progress","playback",hash,Progress(900));await Relay(a,aId,b,"progress");
        await a.PublishSyncAsync("progress","playback",hash,Progress(100));await b.PublishSyncAsync("progress","playback",hash,Progress(800));await Relay(a,aId,b,"progress");await Relay(b,bId,a,"progress");
        Require((await a.ReadSyncRegistersAsync("progress")).Single().Heads.Length==2,"Concurrent backwards progress retained");await a.PublishSyncAsync("progress","playback",hash,Progress(100));await Relay(a,aId,b,"progress");
        var saved=JsonSerializer.Deserialize<PlaybackBookmark>((await b.ReadAsync("sync.playback",hash))!)!;Require(saved.PositionMs==100,"Resolution is not max(position)");
        Guid siteId=Guid.NewGuid();var sites=new[]{new SqliteProfile.SiteState(siteId,"Мой сайт","https://example.org/")};await a.WriteAsync("media.video","sites.v1",JsonSerializer.Serialize(sites));await Relay(a,aId,b,"sources");
        await b.WriteAsync("media.video","sites.v1","[]");await Relay(b,bId,a,"sources");Require((await a.ReadAsync("media.video","sites.v1"))=="[]","Site tombstone applied");
        await using(var exported=await a.CreateSyncSnapshotAsync("sources")){
            await using var staging=await c.StageSyncSnapshotAsync(exported.Manifest,aId,AllDatasets);var all=await Ops(a,"sources");await staging.AddAsync(all.Take(1).ToArray());
            await Denied(async()=>{await c.CommitSyncSnapshotAsync(staging,aId,AllDatasets);},"snapshot-manifest-mismatch");Require((await c.ReadSyncRegistersAsync("sources")).Length==0,"Partial snapshot leaves working projection unchanged");
            await staging.AddAsync(all.Skip(1).ToArray());await c.CommitSyncSnapshotAsync(staging,aId,AllDatasets);var register=(await c.ReadSyncRegistersAsync("sources")).Single();Require(register.Heads.Single().Payload.GetProperty("Deleted").GetBoolean()&&(await c.ReadAsync("media.video","sites.v1"))=="[]","Complete snapshot retains tombstone");
            bool immutable=false;try{await staging.AddAsync([]);}catch(InvalidOperationException){immutable=true;}Require(immutable,"Sealed snapshot cannot mutate during commit");
        }
        // Document projection uses the same durable transaction as real saves.
        await using var docsA=new DocumentLibrary(a,Path.Combine(work,"Documents-A"));await using var docsB=new DocumentLibrary(b,Path.Combine(work,"Documents-B"));var doc=await Import(docsA,"Общий.pdf",Pdf());await Relay(a,aId,b,"documents");
        var remote=Ok(await docsB.GetAsync(doc.Id,Ct));Require(remote.Availability?.Code=="waiting-transfer","Metadata alone never claims an available asset");
        var rootBytes=await Export(docsA,doc,doc.Preferred);var rootFile=Path.Combine(docsB.RootPath,doc.Id.ToString("N"),doc.Preferred.ToString("N")+".pdf");Directory.CreateDirectory(Path.GetDirectoryName(rootFile)!);await File.WriteAllBytesAsync(rootFile,rootBytes);
        var left=Ok(await docsA.SavePdfAsync(new(Guid.NewGuid(),doc.Version),doc.Id,doc.Preferred,[new("note",0,null,"Комментарий A",.2,.3,.1,.1)],false,null,Ct));
        remote=Ok(await docsB.GetAsync(doc.Id,Ct));var right=Ok(await docsB.SavePdfAsync(new(Guid.NewGuid(),remote.Version),remote.Id,remote.Preferred,[new("note",0,null,"Комментарий B",.4,.3,.1,.1)],false,null,Ct));
        await Relay(a,aId,b,"documents");await Relay(b,bId,a,"documents");var conflicted=Ok(await docsA.GetAsync(doc.Id,Ct));Require(conflicted.Heads.Count==2&&conflicted.Revisions.Count==3,"Both immutable PDF branches retained");
        foreach(var revision in right.Revisions.Where(r=>r.Id!=doc.Preferred)){var bytes=await Export(docsB,right,revision.Id);string file=Path.Combine(docsA.RootPath,doc.Id.ToString("N"),revision.Id.ToString("N")+".pdf");await File.WriteAllBytesAsync(file,bytes);Require(Hash(bytes)==revision.Sha256,"Transferred branch SHA");}
        var resolved=Ok(await docsA.PreferAsync(doc.Id,conflicted.Version,left.Preferred,true,Ct));Require(resolved.Heads.Count==1&&resolved.Revisions.Single(r=>r.Id==resolved.Preferred).Parents.Count==2,"Explicit PDF resolution retains both parents");
        await Relay(a,aId,b,"documents");var remoteResolved=Ok(await docsB.GetAsync(doc.Id,Ct));Require(remoteResolved.Heads.SequenceEqual(resolved.Heads)&&remoteResolved.Revisions.Count==4,"Revision DAG converges");
        using(var sql=new Microsoft.Data.Sqlite.SqliteConnection("Data Source="+Path.Combine(aPath,"profile.db"))){await sql.OpenAsync();using var command=sql.CreateCommand();command.CommandText="SELECT count(*) FROM sync_operations WHERE json LIKE '%Documents-A%' OR json LIKE '%profile.db%'";Require(Convert.ToInt32(await command.ExecuteScalarAsync())==0,"No local paths in wire journal");}
        await using var quota=new SqliteProfile(Path.Combine(work,"quota"));await quota.ConfigureSyncAsync(Guid.NewGuid(),4096);int committed=0;bool rejected=false;while(committed<100&&!rejected){try{await quota.PublishSyncAsync("settings","theme","app",Json(committed%2==0?"dark":"light"));committed++;}catch(SyncProtocolException e)when(e.Code=="quota-exceeded"){rejected=true;}}
        Require(rejected&&(await quota.SyncInfoAsync()).Operations==committed,"Quota failure is atomic, history retained");
        await using var restored=new SqliteProfile(Path.Combine(work,"restored"));await restored.ConfigureSyncAsync(aId);var afterRestore=await restored.PublishSyncAsync("settings","theme","app",Json("dark"));Require(afterRestore.Actor.Epoch!=one.Actor.Epoch&&afterRestore.Counter=="1","Restore writer gets a new actor epoch");
        return new{HoleAckBefore=holes.Ack,HoleAckAfter=filled.Ack,DuplicateNoOp=true,IdentityTamperDenied=true,OwnActorForgeryDenied=true,DirectedGrantDenied=true,ConcurrentHeads=true,BackwardResolution=saved.PositionMs,SnapshotInterruptedPreserved=true,TombstoneRetained=true,Document=resolved.Id,Revisions=resolved.Revisions,LocalPathsExcluded=true,QuotaCommitted=committed,QuotaPreserved=true,OldEpoch=one.Actor.Epoch,NewEpoch=afterRestore.Actor.Epoch,Scope="Actual three local SQLite profiles and staged snapshots; network/TLS/Android still require their own end-to-end scenarios"};
    }
}
