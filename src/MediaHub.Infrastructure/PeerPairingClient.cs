namespace MediaHub.Infrastructure;

public sealed partial class PeerPairing {
    public async Task<PeerTrust> RefreshClientStatusAsync(PairStatus status,string tlsServerPin,CancellationToken ct=default){
        await gate.WaitAsync(ct);try{
            var old=(await trust.ListAsync(ct)).SingleOrDefault(p=>p.DeviceId==status.DeviceId)??throw new SyncProtocolException("unknown-pair-claim");ValidateServerStatus(status,tlsServerPin,old,null,null);
            if(old.State=="trusted")return old;
            if(old.LocalConfirmed&&(SyncWire.Json(old.GrantedByPeer)!=SyncWire.Json(status.GrantsAtoB)||old.Transcript!=status.Transcript))throw new SyncProtocolException("pair-grants-mismatch");
            if(old.RemoteConfirmed==status.ConfirmedA&&old.Transcript==status.Transcript)return old;
            return await trust.Update(old.DeviceId,p=>p! with{GrantedByPeer=status.GrantsAtoB,RemoteConfirmed=status.ConfirmedA,Transcript=status.Transcript},ct);
        }finally{gate.Release();}
    }
    void ValidateServerStatus(PairStatus status,string tlsServerPin,PeerTrust? pending,PairInvitation? invitation,PairClaim? claim){
        if(!PeerCertificates.Matches(status.SpkiSha256,tlsServerPin)||status.DeviceId==identity.DeviceId||status.ClaimId==Guid.Empty||status.Name.Length is <1 or >120||status.Name.Any(char.IsControl)||status.State is not ("pending-finalization" or "trusted")||status.ExpiresUtc.Offset!=TimeSpan.Zero)throw new SyncProtocolException("invalid-pair-status");
        status.GrantsAtoB.Validate();status.GrantsBtoA.Validate();PairInvitation.ValidateEndpoint(status.Endpoint);
        if(status.State!="trusted"&&clock()>=status.ExpiresUtc)throw new SyncProtocolException("pair-claim-expired");
        PairAudit audit;
        if(pending!=null){if(pending.DeviceId!=status.DeviceId||pending.ClaimId!=status.ClaimId||pending.SpkiSha256!=tlsServerPin||pending.ExpiresUtc!=status.ExpiresUtc||pending.State=="revoked")throw new SyncProtocolException("pair-status-identity-mismatch");audit=pending.Audit??throw new SyncProtocolException("missing-pair-audit");}
        else{
            if(invitation==null||claim==null||status.DeviceId!=invitation.DeviceId||tlsServerPin!=invitation.SpkiSha256||clock()>=invitation.ExpiresUtc||claim.DeviceId!=identity.DeviceId||claim.WindowId!=invitation.Value.windowId||claim.NonceA!=invitation.Value.nonceA||claim.Secret!=invitation.Value.secret||!PairInvitation.Nonce(claim.NonceB)||SyncWire.Json(claim.OfferedGrants)!=SyncWire.Json(status.GrantsBtoA))throw new SyncProtocolException("pair-status-identity-mismatch");audit=new(claim.WindowId,claim.NonceA,claim.NonceB,invitation.Endpoint,true);
        }
        var digest=Transcript(audit.WindowId,status.ClaimId,status.DeviceId,tlsServerPin,identity.DeviceId,identity.SpkiSha256,audit.NonceA,audit.NonceB,status.ExpiresUtc,status.GrantsAtoB,status.GrantsBtoA);if(!PeerCertificates.Matches(digest,status.Transcript))throw new SyncProtocolException("pair-transcript-mismatch");
    }
    public async Task<PeerTrust> StoreClientClaimAsync(PairInvitation invitation,PairClaim claim,PairStatus status,string tlsServerPin,CancellationToken ct=default){
        await gate.WaitAsync(ct);try{ValidateServerStatus(status,tlsServerPin,null,invitation,claim);return await trust.Update(status.DeviceId,old=>old is {State:"trusted"}?throw new SyncProtocolException("peer-already-trusted"):new(status.DeviceId,tlsServerPin,status.Name,status.Endpoint,status.ClaimId,"pending-finalization",status.GrantsBtoA,status.GrantsAtoB,false,status.ConfirmedA,status.ExpiresUtc,status.Transcript,0,new(claim.WindowId,claim.NonceA,claim.NonceB,invitation.Endpoint,true)),ct);}finally{gate.Release();}
    }
    // Called after the B-side UI has shown both directed grant lists from a
    // fresh, pinned A-side status. Persist intent before sending confirm.
    public async Task<PeerTrust> ConfirmClientLocalAsync(PairStatus status,string tlsServerPin,PeerGrants offeredBtoA,PeerGrants acceptedAtoB,CancellationToken ct=default){
        offeredBtoA.Validate();acceptedAtoB.Validate();await gate.WaitAsync(ct);try{
            var old=(await trust.ListAsync(ct)).SingleOrDefault(p=>p.DeviceId==status.DeviceId)??throw new SyncProtocolException("unknown-pair-claim");ValidateServerStatus(status,tlsServerPin,old,null,null);
            if(!status.ConfirmedA)throw new SyncProtocolException("awaiting-remote-confirmation");if(SyncWire.Json(offeredBtoA)!=SyncWire.Json(status.GrantsBtoA)||SyncWire.Json(acceptedAtoB)!=SyncWire.Json(status.GrantsAtoB)||SyncWire.Json(old.GrantedToPeer)!=SyncWire.Json(offeredBtoA))throw new SyncProtocolException("pair-grants-mismatch");
            return await trust.Update(old.DeviceId,p=>p! with{LocalConfirmed=true,RemoteConfirmed=true,GrantedByPeer=acceptedAtoB,Transcript=status.Transcript,State="pending-finalization"},ct);
        }finally{gate.Release();}
    }
    public async Task<PeerTrust> ApplyClientFinalAsync(PairStatus status,string tlsServerPin,CancellationToken ct=default){
        await gate.WaitAsync(ct);try{var old=(await trust.ListAsync(ct)).SingleOrDefault(p=>p.DeviceId==status.DeviceId)??throw new SyncProtocolException("unknown-pair-claim");ValidateServerStatus(status,tlsServerPin,old,null,null);
            if(!old.LocalConfirmed||!status.ConfirmedA||!status.ConfirmedB||status.State!="trusted"||SyncWire.Json(old.GrantedToPeer)!=SyncWire.Json(status.GrantsBtoA)||SyncWire.Json(old.GrantedByPeer)!=SyncWire.Json(status.GrantsAtoB)||old.Transcript!=status.Transcript)throw new SyncProtocolException("pair-not-finalized");
            if(old.State=="trusted")return old;return await trust.Update(old.DeviceId,p=>p! with{State="trusted",RemoteConfirmed=true},ct);
        }finally{gate.Release();}
    }
}
