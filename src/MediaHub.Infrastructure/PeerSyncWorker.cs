using System.Text.Json;
namespace MediaHub.Infrastructure;

internal sealed class PeerSyncWorker(SqliteProfile profile,PeerTrustStore trust,PeerHttpClient client,Action changed) : IAsyncDisposable {
    sealed record Position(string Pin,long TrustVersion,Guid Epoch,long Push=0,string? Pull=null,bool Bootstrapped=false);
    sealed record Changes(SyncOperation[] operations,string cursor,bool more);
    readonly CancellationTokenSource lifetime=new();
    readonly SemaphoreSlim wake=new(0,1),exchangeGate=new(1,1);
    readonly Dictionary<Guid,PeerExchangeState> states=[];
    readonly Dictionary<Guid,(int Count,DateTimeOffset Next)> failures=[];
    Task? loop;
    internal bool Automatic {get;set;}=true;
    public PeerExchangeState[] States {get{lock(states)return states.Values.ToArray();}}
    public void Start()=>loop??=Task.Run(Run);
    public void Wake(){if(wake.CurrentCount==0)try{wake.Release();}catch(SemaphoreFullException){}}
    void State(Guid id,string status,bool success=false){lock(states){states.TryGetValue(id,out var old);states[id]=new(id,success?DateTimeOffset.UtcNow:old?.LastSuccess,status);}changed();}
    async Task Run(){
        while(!lifetime.IsCancellationRequested){
            try{
                var peers=await trust.ListAsync(lifetime.Token);
                foreach(var peer in peers.Where(p=>p.State=="trusted"&&Automatic)){
                    if(failures.TryGetValue(peer.DeviceId,out var previous)&&previous.Next>DateTimeOffset.UtcNow)continue;
                    try{await ExchangeAsync(peer.DeviceId,lifetime.Token);failures.Remove(peer.DeviceId);}
                    catch(OperationCanceledException)when(lifetime.IsCancellationRequested){throw;}
                    catch(Exception error)when(error is not OutOfMemoryException){
                        string status=error is SyncProtocolException e?e.Code:error is OperationCanceledException?"peer-timeout":"peer-offline";
                        State(peer.DeviceId,status);int count=Math.Min((previous.Count)+1,6);
                        failures[peer.DeviceId]=(count,DateTimeOffset.UtcNow.AddSeconds(Math.Min(60,Math.Pow(2,count-1))+Random.Shared.NextDouble()));
                    }
                }
                await wake.WaitAsync(TimeSpan.FromSeconds(5),lifetime.Token);
            }catch(OperationCanceledException)when(lifetime.IsCancellationRequested){break;}
            catch(Exception e)when(e is not OutOfMemoryException){await profile.RecordAsync("peers.worker-failed",e);await Task.Delay(1000,lifetime.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);}
        }
    }
    public async Task ExchangeAsync(Guid id,CancellationToken ct){
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct,lifetime.Token);ct=stop.Token;
        await exchangeGate.WaitAsync(ct);
        try{
            var peer=(await trust.ListAsync(ct)).SingleOrDefault(p=>p.DeviceId==id&&p.State=="trusted")??throw new SyncProtocolException("peer-not-trusted");
            var principal=await trust.AuthorizeAsync(peer.SpkiSha256,_=>true,ct);
            using var revoked=CancellationTokenSource.CreateLinkedTokenSource(ct,principal.Revoked);ct=revoked.Token;
            State(id,"syncing");
            var info=await Request<JsonElement>(peer,"GET","/peer/v1/info",null,ct);
            if(info.GetProperty("protocol").GetString()!="1.0"||info.GetProperty("deviceId").GetGuid()!=id)throw new SyncProtocolException("unsupported-api");
            var remoteRead=info.GetProperty("readDatasets").Deserialize<string[]>()??[];
            var remoteWrite=info.GetProperty("writeDatasets").Deserialize<string[]>()??[];
            var epoch=(await profile.SyncInfoAsync(ct)).Epoch;
            string key="peer-sync-"+id.ToString("N");var raw=await profile.ReadAsync("host",key,ct);
            Dictionary<string,Position> positions=[];
            if(raw!=null)try{positions=JsonSerializer.Deserialize<Dictionary<string,Position>>(raw)??[];}catch(JsonException){}
            foreach(var dataset in SyncWire.Datasets){
                positions.TryGetValue(dataset,out var position);
                if(position==null||position.Pin!=peer.SpkiSha256||position.TrustVersion!=peer.Version||position.Epoch!=epoch)position=new(peer.SpkiSha256,peer.Version,epoch);
                if(remoteRead.Contains(dataset)&&peer.GrantedToPeer.WriteDatasets.Contains(dataset)){
                    if(!position.Bootstrapped){await Bootstrap(peer,dataset,principal,ct);position=position with{Bootstrapped=true,Pull=null};}
                    for(int pages=0;pages<16;pages++){
                        Changes page;
                        try{page=await Request<Changes>(peer,"GET","/peer/v1/changes?dataset="+dataset+(position.Pull==null?"":"&cursor="+position.Pull),null,ct);}
                        catch(SyncProtocolException e)when(e.Code=="resync-required"){
                            await Bootstrap(peer,dataset,principal,ct);position=position with{Pull=null,Bootstrapped=true};continue;
                        }
                        if(page.operations.Length>256||page.operations.Any(o=>o.Actor.Dataset!=dataset)||!PeerCursorCodec.IsToken(page.cursor))throw new SyncProtocolException("invalid-page");
                        await profile.ImportSyncAsync(id,peer.GrantedToPeer.WriteDatasets.ToHashSet(StringComparer.Ordinal),page.operations,principal,ct);
                        position=position with{Pull=page.cursor};positions[dataset]=position;await Save();
                        if(!page.more)break;if(pages==15)Wake();
                    }
                }
                if(remoteWrite.Contains(dataset)&&peer.GrantedToPeer.ReadDatasets.Contains(dataset)){
                    for(int pages=0;pages<16;pages++){
                        var page=await profile.ReadSyncPageAsync(dataset,position.Push,256,ct);
                        if(page.Operations.Length>0)await Request<SyncImport>(peer,"POST","/peer/v1/changes",page.Operations,ct);
                        position=position with{Push=page.After};positions[dataset]=position;await Save();
                        if(!page.More)break;if(pages==15)Wake();
                    }
                }
                positions[dataset]=position;await Save();
            }
            State(id,"current",true);
            Task Save()=>profile.WriteAsync("host",key,JsonSerializer.Serialize(positions),ct);
        }finally{exchangeGate.Release();}
    }
    async Task Bootstrap(PeerTrust peer,string dataset,PeerAccessLease lease,CancellationToken ct){
        var first=await Request<PeerSnapshotPage>(peer,"GET","/peer/v1/snapshot?dataset="+dataset,null,ct);
        if(first.Manifest==null||first.Manifest.Dataset!=dataset||first.Manifest.Generation!=first.Generation||first.Operations.Length!=0||!first.More)throw new SyncProtocolException("invalid-snapshot-page");
        await using var staging=await profile.StageSyncSnapshotAsync(first.Manifest,peer.DeviceId,peer.GrantedToPeer.WriteDatasets.ToHashSet(StringComparer.Ordinal),ct);
        string cursor=first.Cursor;var seen=new HashSet<string>(StringComparer.Ordinal);long count=0;
        while(true){
            if(!PeerCursorCodec.IsToken(cursor)||!seen.Add(cursor))throw new SyncProtocolException("invalid-snapshot-cursor");
            var page=await Request<PeerSnapshotPage>(peer,"GET","/peer/v1/snapshot?dataset="+dataset+"&cursor="+cursor,null,ct);
            if(page.Manifest!=null||page.Generation!=first.Generation||page.Operations.Length>256)throw new SyncProtocolException("invalid-snapshot-page");
            count=checked(count+page.Operations.Length);if(count>SyncWire.Counter(first.Manifest.Operations,true)||page.More&&page.Operations.Length==0)throw new SyncProtocolException("invalid-snapshot-page");
            await staging.AddAsync(page.Operations,ct);cursor=page.Cursor;if(!page.More)break;
        }
        await profile.CommitSyncSnapshotAsync(staging,peer.DeviceId,peer.GrantedToPeer.WriteDatasets.ToHashSet(StringComparer.Ordinal),lease,ct);
    }
    async Task<T> Request<T>(PeerTrust peer,string method,string target,object? body,CancellationToken ct){
        var response=await client.SendAsync(peer.Endpoint,peer.SpkiSha256,method,target,body,ct);
        if(response.Status!=200){var error=PeerHttp.Json<JsonElement>(response.Body);throw new SyncProtocolException(error.GetProperty("code").GetString()??"peer-request-failed");}return PeerHttp.Json<T>(response.Body);
    }
    public async ValueTask DisposeAsync(){lifetime.Cancel();if(loop!=null)await loop;await exchangeGate.WaitAsync();exchangeGate.Release();lifetime.Dispose();}
}
