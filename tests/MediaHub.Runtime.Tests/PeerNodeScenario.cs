using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure;
using MediaHub.Infrastructure.Downloads;

static partial class DocumentScenarios {
    sealed class PeerMetadataHandler : HttpMessageHandler {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct){
            var response=new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent([1,2,3,4])};response.Headers.ETag=new("\"fixture-v1\"");return Task.FromResult(response);
        }
    }
    sealed class PeerFixture : IAsyncDisposable {
        internal readonly SqliteProfile Profile;
        internal readonly DesktopPeerIdentity Identity;
        internal readonly DownloadManager Downloads;
        internal readonly VideoLibrary Videos;
        internal readonly DocumentLibrary Documents;
        internal readonly MediaDirectory Media;
        internal readonly PeerNode Node;
        PeerFixture(SqliteProfile p,DesktopPeerIdentity identity,DownloadManager downloads,MediaDirectory media,VideoLibrary videos,DocumentLibrary documents,PeerNode node){Profile=p;Identity=identity;Downloads=downloads;Media=media;Videos=videos;Documents=documents;Node=node;}
        internal static async Task<PeerFixture> Open(string root,string name,IPAddress? address=null){
            var profile=new SqliteProfile(Path.Combine(root,"profile"));var identity=await DesktopPeerIdentity.OpenAsync(profile.DirectoryPath);
            var downloads=await DownloadManager.OpenAsync(profile,new DownloadHttp(new PeerMetadataHandler()),startSuspended:true);
            var media=new MediaDirectory(Path.Combine(root,"Media"),downloads);Directory.CreateDirectory(media.RootPath);
            var videos=await VideoLibrary.OpenAsync(profile,media,downloads,new LocalMediaImport(media,profile));var documents=new DocumentLibrary(profile,Path.Combine(root,"Documents"));
            var node=address==null?await PeerNode.OpenForQualificationAsync(profile,identity,name,IPAddress.Loopback,new(videos,media,documents,downloads),automatic:false):await PeerNode.OpenAsync(profile,identity,name,address,new(videos,media,documents,downloads),automatic:false);
            return new(profile,identity,downloads,media,videos,documents,node);
        }
        public async ValueTask DisposeAsync(){try{await Node.DisposeAsync();await Videos.DisposeAsync();await Documents.DisposeAsync();await Downloads.DisposeAsync();await Profile.DisposeAsync();}finally{Identity.DeleteOwnedWindowsKey();}}
    }
    static async Task<object> PeerLanDiscovery(string work){
        var address=PeerNode.LanAddress()??throw new InvalidOperationException("Private desktop interface unavailable");
        string suffix=Guid.NewGuid().ToString("N")[..8];
        await using var a=await PeerFixture.Open(Path.Combine(work,"one"),"Discovery A "+suffix,address);
        await using var b=await PeerFixture.Open(Path.Combine(work,"two"),"Discovery B "+suffix,address);
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(25));
        try{while(!a.Node.Nearby.Any(n=>n.Name==b.Node.State.Name)||!b.Node.Nearby.Any(n=>n.Name==a.Node.State.Name))await Task.Delay(200,deadline.Token);}
        catch{await File.WriteAllTextAsync(Path.Combine(work,"discovery-diagnostics.json"),JsonSerializer.Serialize(new{address=address.ToString(),one=a.Node.DiscoveryDiagnostics,two=b.Node.DiscoveryDiagnostics,noticeA=a.Node.DiscoveryNotice,noticeB=b.Node.DiscoveryNotice,peersA=a.Node.Nearby,peersB=b.Node.Nearby}));throw;}
        Require((await a.Node.ReadAsync()).Length==0&&(await b.Node.ReadAsync()).Length==0,"Discovery cannot create trust");
        bool denied=false;try{await new PeerHttpClient(b.Identity.Transport).SendAsync(a.Node.State.Endpoint,a.Identity.SpkiSha256,"GET","/peer/v1/info",null);}catch(Exception e)when(e is not OutOfMemoryException){denied=true;}
        Require(denied,"Discovered certificate without pairing cannot read the data endpoint");
        return new{passed=true,scenario="N02",variant="lan-discovery",interfaceAddress=address.ToString(),one=a.Node.Nearby,two=b.Node.Nearby,unpairedDataDenied=true,scope="Real UDP mDNS and private-interface TLS between two independent Windows nodes; same physical network interface, not proof of multicast across another router/phone"};
    }
    static async Task PairNodes(PeerFixture a,PeerFixture b,PeerGrants offeredA,PeerGrants offeredB){
        var invitation=await a.Node.InviteAsync();await b.Node.ClaimAsync(invitation.Encode(),offeredB);
        Require((await a.Node.ReadAsync()).Single(p=>p.DeviceId==b.Identity.DeviceId).State=="pending-finalization","Claim has no data rights");
        await a.Node.ConfirmAsync(b.Identity.DeviceId,offeredA,offeredB);var refreshed=await b.Node.RefreshClaimAsync(a.Identity.DeviceId);
        Require(refreshed.RemoteConfirmed&&!refreshed.LocalConfirmed,"Poll shows remote grants without silently accepting them");
        await b.Node.ConfirmAsync(a.Identity.DeviceId,offeredB,offeredA);
        Require(await a.Node.Trust.IsTrustedAsync(b.Identity.SpkiSha256)&&await b.Node.Trust.IsTrustedAsync(a.Identity.SpkiSha256),"Host composition finalizes both directions");
    }
    static async Task<object> PeerNodeSecurity(string work){
        Directory.CreateDirectory(Path.Combine(work,"primitives"));var prior=await PeerSecurity(Path.Combine(work,"primitives"));
        await using var a=await PeerFixture.Open(Path.Combine(work,"host-a"),"Проверочный ПК A");
        await using var b=await PeerFixture.Open(Path.Combine(work,"host-b"),"Проверочный ПК B");
        await using var c=await PeerFixture.Open(Path.Combine(work,"host-c"),"Проверочный ПК C");
        var root=(await a.Node.OwnRootsAsync()).Single(r=>r.Kind=="media");
        var sync=new PeerGrants(["settings"],["settings"],[],[]);
        var grants=new PeerGrants(["settings"],["settings"],[root.Id],[root.Id]);
        await PairNodes(a,b,grants,sync);
        await PairNodes(a,c,new(["settings"],[],[],[]),PeerGrants.None);
        var client=new PeerHttpClient(b.Identity.Transport,true);var other=new PeerHttpClient(c.Identity.Transport,true);
        await a.Profile.PublishSyncAsync("settings","theme","app",Json("light"));
        var begin=await client.SendAsync(a.Node.State.Endpoint,a.Identity.SpkiSha256,"GET","/peer/v1/snapshot?dataset=settings",null);
        var first=PeerHttp.Json<PeerSnapshotPage>(begin.Body);Require(begin.Status==200&&first.Manifest!=null&&first.More,"Wire manifest begins a consistent generation");
        await a.Profile.PublishSyncAsync("settings","theme","app",Json("dark"));
        var crossing=await other.SendAsync(a.Node.State.Endpoint,a.Identity.SpkiSha256,"GET","/peer/v1/snapshot?dataset=settings&cursor="+first.Cursor,null);
        Require(crossing.Status==409&&Code(crossing)=="resync-required","Snapshot cursor cannot cross authenticated peer identity");
        var altered=first.Cursor[..^2]+(first.Cursor[^2]=='a'?"b":"a")+first.Cursor[^1];
        var forged=await client.SendAsync(a.Node.State.Endpoint,a.Identity.SpkiSha256,"GET","/peer/v1/snapshot?dataset=settings&cursor="+altered,null);
        Require(forged.Status==409,"Authenticated cursor rejects tampering");
        await using(var stage=await b.Profile.StageSyncSnapshotAsync(first.Manifest!,a.Identity.DeviceId,new HashSet<string>{"settings"})){
            string cursor=first.Cursor;while(true){var response=await client.SendAsync(a.Node.State.Endpoint,a.Identity.SpkiSha256,"GET","/peer/v1/snapshot?dataset=settings&cursor="+cursor,null);var page=PeerHttp.Json<PeerSnapshotPage>(response.Body);Require(response.Status==200&&page.Generation==first.Generation&&page.Manifest==null,"Frozen page generation");await stage.AddAsync(page.Operations);cursor=page.Cursor;if(!page.More)break;}
            var lease=await b.Node.Trust.AuthorizeAsync(a.Identity.SpkiSha256,g=>g.WriteDatasets.Contains("settings"));
            await b.Profile.CommitSyncSnapshotAsync(stage,a.Identity.DeviceId,new HashSet<string>{"settings"},lease,Ct);
            Require((await b.Profile.ReadSyncRegistersAsync("settings")).Single(r=>r.Kind=="theme").Heads.Single().Payload.GetString()=="light","Snapshot excludes a later live mutation");
            await b.Node.SetGrantsAsync(a.Identity.DeviceId,PeerGrants.None);
            bool denied=false;try{await b.Profile.CommitSyncSnapshotAsync(stage,a.Identity.DeviceId,new HashSet<string>{"settings"},lease,Ct);}catch(Exception e)when(e is OperationCanceledException or SyncProtocolException){denied=true;}Require(denied,"Revoked write lease cannot commit even a fully validated staging profile");
        }
        var jobDenied=await client.SendAsync(a.Node.State.Endpoint,a.Identity.SpkiSha256,"GET","/peer/v1/jobs",null);
        var commandDenied=await client.SendAsync(a.Node.State.Endpoint,a.Identity.SpkiSha256,"POST","/peer/v1/commands/control",new PeerControlRequest(Guid.NewGuid(),Guid.NewGuid(),"1","pause"));
        Require(jobDenied.Status==403&&commandDenied.Status==403,"File and sync grants confer no remote download rights");
        byte[] chunk=new byte[1024*1024];RandomNumberGenerator.Fill(chunk);string source=Path.Combine(a.Media.RootPath,"transport-fixture.mp4");
        await using(var output=File.Create(source))for(int n=0;n<48;n++)await output.WriteAsync(chunk);
        Ok(await a.Videos.RefreshAsync(true,Ct));var pageFiles=await b.Node.RemoteFilesAsync(a.Identity.DeviceId,root.Id);var asset=pageFiles.Files.Single();
        Require(asset.Bytes==new System.IO.FileInfo(source).Length.ToString()&&JsonSerializer.Serialize(pageFiles).IndexOf(a.Media.RootPath,StringComparison.Ordinal)<0,"Only granted ready asset metadata, without paths");
        var outside=await other.SendAsync(a.Node.State.Endpoint,a.Identity.SpkiSha256,"GET","/peer/v1/library?root="+root.Id,null);Require(outside.Status==403,"Other trusted peer cannot browse this root");
        await using(var stream=await b.Node.OpenAssetAsync(a.Identity.DeviceId,asset)){
            stream.Position=1024*1024+31;byte[] read=new byte[71];await stream.ReadExactlyAsync(read);Require(read.SequenceEqual(chunk.Skip(31).Take(71)),"Real Range/If-Range response returns the independently expected offset bytes");
        }
        using(var cancel=new CancellationTokenSource()){
            bool interrupted=false;try{await b.Node.CopyAsync(a.Identity.DeviceId,asset,(received,_)=>{if(received>=4*1024*1024)cancel.Cancel();},cancel.Token);}catch(OperationCanceledException){interrupted=true;}
            Require(interrupted&&Ok(await b.Videos.ReadAsync(Ct)).Videos.Count==0,"Interrupted copy leaves no ready library item");
        }
        long resumed=-1;var copied=await b.Node.CopyAsync(a.Identity.DeviceId,asset,(received,_)=>{if(resumed<0)resumed=received;});
        var local=Ok(await b.Videos.ReadAsync(Ct)).Videos.Single();Require(copied.Item==local.Id&&resumed>=4*1024*1024&&local.Sha256==asset.Sha256&&await VideoLibrary.HashAsync(local.DisplayPath,Ct)==asset.Sha256,"Resume commits exactly one independently verified local file");
        await using(var active=await b.Node.OpenAssetAsync(a.Identity.DeviceId,asset)){
            await a.Node.SetGrantsAsync(b.Identity.DeviceId,grants with{ReadRoots=[]});
            bool aborted=false;long buffered=0;using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(8));
            try{while(true){int n=await active.ReadAsync(chunk,timeout.Token);if(n==0)break;buffered+=n;}}catch(Exception e)when(e is IOException or OperationCanceledException){aborted=true;}
            Require(aborted&&buffered<active.Length,"Removing root grant aborts the already active TLS asset stream");
        }
        bool newDenied=false;try{await using var denied=await b.Node.OpenAssetAsync(a.Identity.DeviceId,asset);}catch(SyncProtocolException e)when(e.Code=="grant-denied"){newDenied=true;}Require(newDenied,"New asset request denied after grant removal");
        await a.Node.SetGrantsAsync(b.Identity.DeviceId,grants with{DownloadRead=true,DownloadControl=true});Require((await b.Node.RemoteJobsAsync(a.Identity.DeviceId)).Length==0,"Separate queue read grant works without exposing destination paths");
        var draft=await b.Node.PrepareRemoteAsync(a.Identity.DeviceId,"https://fixtures.invalid/owned.bin");
        var plan=await b.Node.PlanRemoteAsync(a.Identity.DeviceId,draft.Draft,draft.Files.Select(f=>f.Id).ToArray());
        var command=new PeerEnqueueRequest(Guid.NewGuid(),plan.Plan,plan.Digest);var receipt=await b.Node.EnqueueRemoteAsync(a.Identity.DeviceId,command);
        var repeated=await b.Node.EnqueueRemoteAsync(a.Identity.DeviceId,command);var durable=await b.Node.RemoteReceiptAsync(a.Identity.DeviceId,command.Command);
        Require(receipt==repeated&&receipt==durable&&(await b.Node.RemoteJobsAsync(a.Identity.DeviceId)).Length==1,"Same principal/UUID/digest returns one durable enqueue receipt and one queued job");
        var pause=new PeerControlRequest(Guid.NewGuid(),receipt.Job.Id,receipt.Job.Version,"pause");var paused=await b.Node.ControlRemoteAsync(a.Identity.DeviceId,pause);
        Require(paused==await b.Node.ControlRemoteAsync(a.Identity.DeviceId,pause)&&paused.Job.State=="Paused","Control retry returns its original receipt without another transition");
        bool reused=false;try{await b.Node.ControlRemoteAsync(a.Identity.DeviceId,pause with{Action="resume"});}catch(SyncProtocolException e)when(e.Code=="command-id-reused"){reused=true;}Require(reused,"Command UUID cannot be reused for a different intent");
        var oldAccess=await a.Node.Trust.AuthorizeAsync(b.Identity.SpkiSha256,g=>g.DownloadControl);
        await a.Node.SetGrantsAsync(b.Identity.DeviceId,grants with{DownloadRead=true});
        bool atomicDenied=false;try{await a.Downloads.PeerControlAsync(oldAccess with{Revoked=CancellationToken.None},new(Guid.NewGuid(),paused.Job.Version),paused.Job.Id,"resume",Ct);}catch(SyncProtocolException e)when(e.Code=="grant-denied"){atomicDenied=true;}
        Require(atomicDenied&&(await b.Node.RemoteJobsAsync(a.Identity.DeviceId)).Single().State=="Paused","Durable authorization check rejects a stale grant version and rolls back in-memory job mutation");
        await a.Node.RevokeAsync(b.Identity.DeviceId);await TransportDenied(async()=>{_ =await client.SendAsync(a.Node.State.Endpoint,a.Identity.SpkiSha256,"GET","/peer/v1/info",null);});
        return new{Platform="Windows CNG; real TLS1.3/mTLS loopback",PrimitiveQualification=prior,HostMutualPairing=true,SnapshotFrozenAndPeerBound=true,SnapshotTamperingDenied=true,CommitRechecksCurrentWriteLease=true,RootAndDownloadRightsSeparated=true,RangeOffsetVerified=true,InterruptedCopyNotPublished=true,ResumedAt=resumed,VerifiedSha256=asset.Sha256,ActiveStreamRevoked=true,NewRequestDenied=true,QueueReadScoped=true,EnqueueAndControlReceiptsDurableIdempotent=true,CommandReuseDenied=true,StaleCommandGrantAtomicRollback=true,FullRevokeBlocksHandshake=true,Scope="Backend security only. Media bytes are own random transport fixture, not a decoded video. Upstream HTTPS metadata is a private HttpMessageHandler fixture; receiver commands/trust/TLS/SQLite/filesystem are real, queued jobs are suspended. No Windows UI, LAN discovery, Linux or Android runtime qualification; automatic worker intentionally suspended in this security variant."};
    }
}
