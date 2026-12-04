using System.Text.Json;
namespace MediaHub.Infrastructure;

public sealed class PeerDataApi(SqliteProfile profile,IPeerIdentity identity,PeerTrustStore trust,PeerHostServices? services=null) : IAsyncDisposable {
    readonly PeerSnapshotApi snapshots=new(profile,trust);
    readonly PeerCursorCodec cursors=new();
    readonly PeerFiles? files=services==null?null:new(profile,trust,services);
    readonly PeerCommandsApi? commands=services==null?null:new(trust,services);
    internal Task<PeerRoot[]> OwnRootsAsync(CancellationToken ct)=>files==null?Task.FromResult(Array.Empty<PeerRoot>()):files.Roots(ct);
    public async Task<PeerHttpResponse> HandleAsync(PeerHttpRequest request,CancellationToken ct){
        if(commands!=null&&(request.Target=="/peer/v1/jobs"||request.Target.StartsWith("/peer/v1/commands/",StringComparison.Ordinal)||request.Target.StartsWith("/peer/v1/receipts/",StringComparison.Ordinal)))return await commands.HandleAsync(request,ct);
        if(request.Method=="GET"&&request.Target=="/peer/v1/info"){
            var lease=await trust.AuthorizeAsync(request.RemoteSpki,_=>true,ct);return PeerHttpResponse.Json(200,new{protocol="1.0",deviceId=identity.DeviceId,readDatasets=lease.Peer.GrantedToPeer.ReadDatasets,writeDatasets=lease.Peer.GrantedToPeer.WriteDatasets,browseRoots=lease.Peer.GrantedToPeer.BrowseRoots,readRoots=lease.Peer.GrantedToPeer.ReadRoots,capabilities=files==null?new[]{"causal-journal","staged-snapshot"}:new[]{"causal-journal","staged-snapshot","asset-range"}}) with{Revoked=lease.Revoked};
        }
        if(files!=null){
            if(request.Method=="GET"&&request.Target=="/peer/v1/roots"){
                var lease=await trust.AuthorizeAsync(request.RemoteSpki,_=>true,ct);var roots=await files.Roots(ct);
                return PeerHttpResponse.Json(200,roots.Where(r=>lease.Peer.GrantedToPeer.BrowseRoots.Contains(r.Id)||lease.Peer.GrantedToPeer.ReadRoots.Contains(r.Id)).ToArray()) with{Revoked=lease.Revoked};
            }
            if(request.Target.StartsWith("/peer/v1/library?",StringComparison.Ordinal)||request.Target.StartsWith("/peer/v1/assets/",StringComparison.Ordinal))return await files.HandleAsync(request,ct);
        }
        if(request.Method=="GET"&&request.Target.StartsWith("/peer/v1/snapshot?",StringComparison.Ordinal))return await snapshots.HandleAsync(request,ct);
        if(request.Method=="GET"&&request.Target.StartsWith("/peer/v1/changes?",StringComparison.Ordinal)){
            var query=Query(request.Target);if(!query.TryGetValue("dataset",out var dataset)||!SyncWire.Datasets.Contains(dataset)||query.Keys.Any(k=>k is not ("dataset" or "cursor" or "limit")))throw new SyncProtocolException("invalid-query");
            var lease=await trust.AuthorizeAsync(request.RemoteSpki,g=>g.ReadDatasets.Contains(dataset),ct);long after=0;
            if(query.TryGetValue("cursor",out var token)){var cursor=cursors.Decode(token,lease,dataset);if(cursor.Generation!=Guid.Empty)throw new SyncProtocolException("resync-required");after=cursor.After;}
            int limit=256;if(query.TryGetValue("limit",out var raw)&&(!int.TryParse(raw,out limit)||limit is <1 or >256))throw new SyncProtocolException("invalid-limit");using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct,lease.Revoked);var page=await profile.ReadSyncPageAsync(dataset,after,limit,stop.Token);
            string next=cursors.Encode(new(lease.Peer.DeviceId,request.RemoteSpki,lease.Peer.Version,dataset,page.After,Guid.Empty,DateTimeOffset.UtcNow.AddMinutes(30).ToUnixTimeSeconds()));
            stop.Token.ThrowIfCancellationRequested();return PeerHttpResponse.Json(200,new{operations=page.Operations,cursor=next,more=page.More}) with{Revoked=lease.Revoked};
        }
        if(request.Method=="POST"&&request.Target=="/peer/v1/changes"){
            var ops=PeerHttp.Json<SyncOperation[]>(request.Body);var lease=await trust.AuthorizeAsync(request.RemoteSpki,g=>ops.All(o=>g.WriteDatasets.Contains(o.Actor.Dataset)),ct);using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct,lease.Revoked);
            var result=await profile.ImportSyncAsync(lease.Peer.DeviceId,lease.Peer.GrantedToPeer.WriteDatasets.ToHashSet(StringComparer.Ordinal),ops,lease,stop.Token);return PeerHttpResponse.Json(200,result) with{Revoked=lease.Revoked};
        }
        // A data listener never delegates unknown routes to pairing, even when
        // its TLS client presents a known/pending public key.
        throw new SyncProtocolException("not-found");
    }
    internal static Dictionary<string,string> Query(string target){var result=new Dictionary<string,string>(StringComparer.Ordinal);foreach(var part in target[(target.IndexOf('?')+1)..].Split('&')){int equals=part.IndexOf('=');if(equals<1||!result.TryAdd(Uri.UnescapeDataString(part[..equals]),Uri.UnescapeDataString(part[(equals+1)..])))throw new SyncProtocolException("invalid-query");}return result;}
    public async ValueTask DisposeAsync(){await snapshots.DisposeAsync();cursors.Dispose();files?.Dispose();}
}
