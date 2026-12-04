using System.Net;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using MediaHub.Infrastructure;

static partial class DocumentScenarios {
    static async Task TransportDenied(Func<Task> action){try{await action();}catch(Exception e)when(e is AuthenticationException or IOException or OperationCanceledException){return;}throw new InvalidOperationException("Expected transport denial");}
    static string Code(PeerHttpResponse response)=>JsonDocument.Parse(response.Body).RootElement.GetProperty("code").GetString()!;
    static async Task<object> PeerSecurity(string work){
        Require(OperatingSystem.IsWindows(),"This variant qualifies Windows CNG/SslStream; Linux/Android remain separate");
        string aPath=Path.Combine(work,"A"),bPath=Path.Combine(work,"B"),evilPath=Path.Combine(work,"unknown");DesktopPeerIdentity? a=null,b=null,evil=null;
        try{
            a=await DesktopPeerIdentity.OpenAsync(aPath);b=await DesktopPeerIdentity.OpenAsync(bPath);evil=await DesktopPeerIdentity.OpenAsync(evilPath);
            string originalPin=a.SpkiSha256;Guid originalId=a.DeviceId;using(var reopened=await DesktopPeerIdentity.OpenAsync(aPath))Require(reopened.DeviceId==originalId&&reopened.SpkiSha256==originalPin&&reopened.Persistent,"Protected identity survives reopening");
            bool exportDenied=false;using(var key=a.Certificate.GetECDsaPrivateKey()){try{_ =key!.ExportPkcs8PrivateKey();}catch(CryptographicException){exportDenied=true;}}Require(exportDenied,"CNG rejects private key export");
            var cloned=Path.Combine(work,"cloned");Directory.CreateDirectory(cloned);File.Copy(Path.Combine(aPath,"peer-identity.json"),Path.Combine(cloned,"peer-identity.json"));bool cloneDenied=false;try{using var wrong=await DesktopPeerIdentity.OpenAsync(cloned);}catch(PeerIdentityUnavailableException e)when(e.Code=="identity-profile-mismatch"){cloneDenied=true;}Require(cloneDenied,"Copied profile does not clone private identity");
            await using var aProfile=new SqliteProfile(aPath);await using var bProfile=new SqliteProfile(bPath);await aProfile.ConfigureSyncAsync(a.DeviceId);await bProfile.ConfigureSyncAsync(b.DeviceId);
            await using var aTrust=new PeerTrustStore(aProfile,a);await using var bTrust=new PeerTrustStore(bProfile,b);
            DateTimeOffset now=DateTimeOffset.UtcNow;await using var pairing=new PeerPairing(a,aTrust,"ПК A","https://127.0.0.1:41200/",()=>now);await using var bPairing=new PeerPairing(b,bTrust,"ПК B","https://127.0.0.1:41201/",()=>now);
            await using var pairServer=new PeerHttpServer(a.Transport.Listen(IPAddress.Loopback,0,_=>true),pairing.HandleAsync,2);string endpoint="https://127.0.0.1:"+pairServer.Port+"/";
            var client=new PeerHttpClient(b.Transport,true);var unknownClient=new PeerHttpClient(evil.Transport,true);
            await TransportDenied(async()=>{_ =await client.SendAsync(endpoint,evil.SpkiSha256,"GET","/pair/v1/status?claim="+Guid.NewGuid().ToString("N"),null);});
            var invitation=await pairing.OpenAsync(endpoint);var decoded=PairInvitation.Decode(invitation.Encode(),now);
            var proposed=new PeerGrants(["settings"],["progress"],[],[],true,false);var granted=new PeerGrants(["progress","settings"],["settings"],[],[],false,false);
            var claim=new PairClaim(decoded.Value.windowId,decoded.Value.nonceA,Convert.ToHexString(RandomNumberGenerator.GetBytes(16)),decoded.Value.secret,b.DeviceId,"ПК B","https://127.0.0.1:41201/",proposed);
            var dataOnPair=await client.SendAsync(endpoint,a.SpkiSha256,"GET","/peer/v1/info",null);Require(dataOnPair.Status==404,"Separate pairing listener does not expose data");
            var response=await client.SendAsync(endpoint,a.SpkiSha256,"POST","/pair/v1/claim",claim);Require(response.Status==200,"Real mTLS claim");var pending=PeerHttp.Json<PairStatus>(response.Body);await bPairing.StoreClientClaimAsync(decoded,claim,pending,a.SpkiSha256);
            Require(!(await aTrust.IsTrustedAsync(b.SpkiSha256))&&!(await bTrust.IsTrustedAsync(a.SpkiSha256)),"Claim alone grants no data rights");
            await Denied(async()=>{await aTrust.AuthorizeAsync(b.SpkiSha256,_=>true);},"unauthenticated");
            var replay=await client.SendAsync(endpoint,a.SpkiSha256,"POST","/pair/v1/claim",claim);Require(PeerHttp.Json<PairStatus>(replay.Body).ClaimId==pending.ClaimId,"Same claim retry returns same pending identity");
            var stolen=await unknownClient.SendAsync(endpoint,a.SpkiSha256,"POST","/pair/v1/claim",claim);Require(stolen.Status==409&&Code(stolen)=="pair-window-reserved","Different TLS identity cannot reserve used invitation");
            var aConfirmation=await pairing.ConfirmLocalAsync(b.DeviceId,granted);Require(aConfirmation.ConfirmedA&&!aConfirmation.ConfirmedB&&aConfirmation.Transcript!=pending.Transcript,"Directed grant confirmation bound into transcript");await bPairing.ConfirmClientLocalAsync(aConfirmation,a.SpkiSha256,proposed,granted);
            var finalResponse=await client.SendAsync(endpoint,a.SpkiSha256,"POST","/pair/v1/confirm",new{ClaimId=pending.ClaimId,AcceptedAtoB=granted,OfferedBtoA=proposed});Require(finalResponse.Status==200,"Mutual confirmation");
            // Deliberately discard the final reply; the client remains pending.
            Require(!await bTrust.IsTrustedAsync(a.SpkiSha256),"Lost final reply does not invent local trust");
            var finalStatus=await client.SendAsync(endpoint,a.SpkiSha256,"GET","/pair/v1/status?claim="+pending.ClaimId.ToString("N"),null);Require(finalStatus.Status==200,"Status recovers lost final reply");await bPairing.ApplyClientFinalAsync(PeerHttp.Json<PairStatus>(finalStatus.Body),a.SpkiSha256);
            Require(await aTrust.IsTrustedAsync(b.SpkiSha256)&&await bTrust.IsTrustedAsync(a.SpkiSha256),"Both trusted only after confirmations");
            await using var reloadedTrust=new PeerTrustStore(aProfile,a);Require(await reloadedTrust.IsTrustedAsync(b.SpkiSha256),"Trust persisted without secret");
            var api=new PeerDataApi(aProfile,a,aTrust);await using var dataServer=new PeerHttpServer(a.Transport.Listen(IPAddress.Loopback,0,pin=>aTrust.IsTrustedAsync(pin).GetAwaiter().GetResult()),api.HandleAsync,2);string dataEndpoint="https://127.0.0.1:"+dataServer.Port+"/";
            await TransportDenied(async()=>{_ =await unknownClient.SendAsync(dataEndpoint,a.SpkiSha256,"GET","/peer/v1/info",null);});
            Require((await client.SendAsync(dataEndpoint,a.SpkiSha256,"GET","/peer/v1/info",null)).Status==200,"Trusted data mTLS");
            var badDataset=await client.SendAsync(dataEndpoint,a.SpkiSha256,"GET","/peer/v1/changes?dataset=documents",null);Require(badDataset.Status==403,"Directed dataset grant enforced");
            var published=await bProfile.PublishSyncAsync("settings","theme","app",Json("light"));var imported=await client.SendAsync(dataEndpoint,a.SpkiSha256,"POST","/peer/v1/changes",new[]{published});Require(imported.Status==200&&(await aProfile.ReadSyncRegistersAsync("settings")).Single().Heads.Single().Id==published.Id,"Authorized real HTTP journal import");
            var changes=await client.SendAsync(dataEndpoint,a.SpkiSha256,"GET","/peer/v1/changes?dataset=settings&limit=1",null);Require(changes.Status==200,"Authorized page read");var token=JsonDocument.Parse(changes.Body).RootElement.GetProperty("cursor").GetString()!;
            var wrongCursor=await client.SendAsync(dataEndpoint,a.SpkiSha256,"GET","/peer/v1/changes?dataset=progress&cursor="+token,null);Require(wrongCursor.Status==409&&Code(wrongCursor)=="resync-required","Cursor is dataset bound");
            var active=await aTrust.AuthorizeAsync(b.SpkiSha256,_=>true);await aTrust.RevokeAsync(b.DeviceId);Require(active.Revoked.IsCancellationRequested,"Revocation cancels existing access lease");await TransportDenied(async()=>{_ =await client.SendAsync(dataEndpoint,a.SpkiSha256,"GET","/peer/v1/info",null);});
            var afterRevoke=await client.SendAsync(endpoint,a.SpkiSha256,"GET","/pair/v1/status?claim="+pending.ClaimId.ToString("N"),null);Require(afterRevoke.Status==409&&Code(afterRevoke)=="peer-revoked","Finalization retry cannot revive revoked trust");
            var shortInvitation=await pairing.OpenAsync(endpoint);now=now.AddSeconds(121);bool expired=false;try{PairInvitation.Decode(shortInvitation.Encode(),now);}catch(SyncProtocolException e)when(e.Code=="expired-or-invalid-invitation"){expired=true;}Require(expired,"Expired invitation rejected client side");
            var expiredClaim=claim with{WindowId=shortInvitation.Value.windowId,NonceA=shortInvitation.Value.nonceA,Secret=shortInvitation.Value.secret};var expiredReply=await client.SendAsync(endpoint,a.SpkiSha256,"POST","/pair/v1/claim",expiredClaim);Require(expiredReply.Status==409&&Code(expiredReply)=="pair-window-expired","Expired invitation rejected server side");
            var brute=await pairing.OpenAsync(endpoint);var badClaim=claim with{WindowId=brute.Value.windowId,NonceA=brute.Value.nonceA,Secret=new string('0',64)};for(int attempt=0;attempt<5;attempt++){var bad=await client.SendAsync(endpoint,a.SpkiSha256,"POST","/pair/v1/claim",badClaim);Require(Code(bad)=="invalid-pair-secret","Bad secret rejected");}var closed=await client.SendAsync(endpoint,a.SpkiSha256,"POST","/pair/v1/claim",badClaim);Require(Code(closed)=="pair-window-expired","Five attempts close window");
            var state=await aProfile.ReadPeersAsync(false,Ct);Require(state!=null&&!state.Contains(claim.Secret,StringComparison.Ordinal)&&!state.Contains("PRIVATE KEY",StringComparison.Ordinal),"No invitation/private key persisted in trust DB");
            return new{Platform="Windows CNG + real TLS1.3/mTLS loopback",PersistentIdentity=originalId,Spki=originalPin,PrivateExportDenied=exportDenied,CloneDenied=cloneDenied,WrongPinDenied=true,UnknownDataCertificateDenied=true,PairDataSeparation=true,DuplicateClaimStable=true,InvitationReservation=true,MutualDirectedGrants=true,TranscriptBound=true,LostFinalReplyRecovered=true,RealHttpJournalImport=true,CursorBound=true,RevocationCancelledLease=true,ExpiredInvitationDenied=true,FiveAttemptsCloseWindow=true,NoSecretsInDatabase=true,Scope="Backend qualification; Linux/Android Keystore/native TLS, UI/discovery/LAN and active asset-stream revocation still require native end-to-end scenarios"};
        }finally{if(a!=null){a.DeleteOwnedWindowsKey();a.Dispose();}if(b!=null){b.DeleteOwnedWindowsKey();b.Dispose();}if(evil!=null){evil.DeleteOwnedWindowsKey();evil.Dispose();}}
    }
}
