namespace MediaHub.Infrastructure;

public sealed record PeerSnapshotPage(SyncSnapshotManifest? Manifest,Guid Generation,SyncOperation[] Operations,string Cursor,bool More);

// Frozen generations and opaque cursors are bounded, short-lived, and bound to
// both the authenticated key and the current durable grant version. A restart
// deliberately requires a fresh bootstrap, never a cursor into a live database.
internal sealed class PeerSnapshotApi(SqliteProfile profile,PeerTrustStore trust) : IAsyncDisposable {
    sealed record Frozen(SyncSnapshot Snapshot,Guid Peer,string Pin,long Version,DateTimeOffset Expires);
    readonly Dictionary<Guid,Frozen> frozen=[];
    readonly PeerCursorCodec cursors=new();
    readonly SemaphoreSlim gate=new(1,1);
    public async Task<PeerHttpResponse> HandleAsync(PeerHttpRequest request,CancellationToken ct){
        var query=PeerDataApi.Query(request.Target);
        if(!query.TryGetValue("dataset",out var dataset)||!SyncWire.Datasets.Contains(dataset)||query.Keys.Any(k=>k is not ("dataset" or "cursor")))throw new SyncProtocolException("invalid-query");
        var lease=await trust.AuthorizeAsync(request.RemoteSpki,g=>g.ReadDatasets.Contains(dataset),ct);
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct,lease.Revoked);
        await gate.WaitAsync(stop.Token);
        try{
            foreach(var id in frozen.Where(p=>p.Value.Expires<=DateTimeOffset.UtcNow).Select(p=>p.Key).ToArray())await Remove(id);
            foreach(var id in frozen.Where(p=>p.Value.Peer==lease.Peer.DeviceId&&p.Value.Version!=lease.Peer.Version).Select(p=>p.Key).ToArray())await Remove(id);
            Frozen value;long after;string token;
            if(!query.TryGetValue("cursor",out var supplied)){
                value=frozen.Values.FirstOrDefault(v=>v.Peer==lease.Peer.DeviceId&&v.Pin==request.RemoteSpki&&v.Version==lease.Peer.Version&&v.Snapshot.Manifest.Dataset==dataset)!;
                if(value!=null)return PeerHttpResponse.Json(200,new PeerSnapshotPage(value.Snapshot.Manifest,value.Snapshot.Manifest.Generation,[],NewCursor(value,0),true)) with{Revoked=lease.Revoked};
                if(frozen.Count>=8)throw new SyncProtocolException("snapshot-quota");
                var snapshot=await profile.CreateSyncSnapshotAsync(dataset,stop.Token);
                value=new(snapshot,lease.Peer.DeviceId,request.RemoteSpki,lease.Peer.Version,DateTimeOffset.UtcNow.AddMinutes(15));
                frozen.Add(snapshot.Manifest.Generation,value);token=NewCursor(value,0);
                // Manifest is its own bounded message. A large causal frontier
                // cannot crowd a valid 768KiB operation out of the first page.
                return PeerHttpResponse.Json(200,new PeerSnapshotPage(snapshot.Manifest,snapshot.Manifest.Generation,[],token,true)) with{Revoked=lease.Revoked};
            }
            var cursor=cursors.Decode(supplied,lease,dataset);
            if(!frozen.TryGetValue(cursor.Generation,out value!)||value.Peer!=lease.Peer.DeviceId||value.Pin!=request.RemoteSpki||value.Version!=lease.Peer.Version||value.Snapshot.Manifest.Dataset!=dataset)throw new SyncProtocolException("resync-required");
            after=cursor.After;var page=await value.Snapshot.ReadAsync(after,256,stop.Token);
            token=NewCursor(value,page.After);
            stop.Token.ThrowIfCancellationRequested();
            return PeerHttpResponse.Json(200,new PeerSnapshotPage(null,cursor.Generation,page.Operations,token,page.More)) with{Revoked=lease.Revoked};
        }finally{gate.Release();}
    }
    string NewCursor(Frozen value,long after)=>cursors.Encode(new(value.Peer,value.Pin,value.Version,value.Snapshot.Manifest.Dataset,after,value.Snapshot.Manifest.Generation,value.Expires.ToUnixTimeSeconds()));
    async Task Remove(Guid id){if(frozen.Remove(id,out var value))await value.Snapshot.DisposeAsync();}
    public async ValueTask DisposeAsync(){await gate.WaitAsync();try{foreach(var id in frozen.Keys.ToArray())await Remove(id);cursors.Dispose();}finally{gate.Release();}}
}
