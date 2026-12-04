namespace MediaHub.Infrastructure;
internal sealed record PeerPlaybackSource(PeerNode Node,Guid Peer,PeerFile Asset){
    internal PlaybackFile Metadata(Guid video)=>new(video,"",Asset.Sha256,Asset.Name);
    internal Task<PeerRemoteAssetStream> OpenAsync(CancellationToken ct)=>Node.OpenAssetAsync(Peer,Asset,ct);
}
