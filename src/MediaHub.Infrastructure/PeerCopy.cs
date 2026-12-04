using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure.Downloads;
namespace MediaHub.Infrastructure;

public sealed record PeerCopyResult(string Kind,Guid Item);
public sealed partial class PeerNode {
    sealed record CopyIdentity(Guid Peer,string Pin,string Root,string Hash,string Bytes,Guid Document,Guid Revision);
    readonly SemaphoreSlim copies=new(2,2);
    public async Task<PeerCopyResult> CopyAsync(Guid id,PeerFile file,Action<long,long>? progress=null,CancellationToken ct=default){
        if(services==null)throw new SyncProtocolException("storage-unavailable");
        if(file.Document==Guid.Empty?!MediaDirectory.IsVideo("v."+file.Format):file.Format is not ("pdf" or "epub" or "fb2"))throw new SyncProtocolException("unsupported-asset");
        var peer=await Trusted(id,ct);var lease=await Trust.AuthorizeAsync(peer.SpkiSha256,_=>true,ct);
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct,lease.Revoked,lifetime.Token);ct=stop.Token;
        long bytes=SyncWire.Counter(file.Bytes,true);if(bytes<=0||bytes>64L*1024*1024*1024||file.Document!=Guid.Empty&&bytes>DocumentLibrary.MaxFileBytes)throw new SyncProtocolException("asset-quota");
        if(file.Document!=Guid.Empty){var known=await services.Documents.GetAsync(file.Document,ct);if(!known.Success||!known.Value!.Revisions.Any(r=>r.Id==file.Revision&&r.Sha256.Equals(file.Sha256,StringComparison.OrdinalIgnoreCase)&&r.Bytes==bytes))throw new SyncProtocolException("document-metadata-required");}
        if(!Guid.TryParseExact(file.Root,"N",out var root)||root==Guid.Empty||file.Sha256.Length!=64||!file.Sha256.All(char.IsAsciiHexDigit)||file.Name.Length>512||file.Name.Any(char.IsControl))throw new SyncProtocolException("invalid-asset");
        var identity=new CopyIdentity(id,peer.SpkiSha256,file.Root,file.Sha256,file.Bytes,file.Document,file.Revision);
        string key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(identity))));
        string stage=DownloadPaths.Safe(profile.DirectoryPath,"peer-transfers/"+key+".partial");Directory.CreateDirectory(Path.GetDirectoryName(stage)!);DownloadPaths.CheckLinks(stage);
        await copies.WaitAsync(ct);try{
            await using var exclusive=new FileStream(stage+".lease",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            // Same peer/root/hash always resumes the same owned partial. It is
            // never placed under Media or marked available before verification.
            await using(var destination=new FileStream(stage,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None,1024*1024,FileOptions.Asynchronous|FileOptions.SequentialScan)){
                if(destination.Length>bytes)throw new SyncProtocolException("partial-conflict");
                long offset=destination.Length;
                long? free=DownloadPaths.Free(profile.DirectoryPath);if(free!=null&&free<bytes-offset+1024*1024)throw new SyncProtocolException("waiting-storage");
                if(offset<bytes){
                    await using var source=await OpenAssetAsync(id,file,ct);source.Position=offset;destination.Position=offset;
                    byte[] buffer=new byte[1024*1024];progress?.Invoke(offset,bytes);
                    while(offset<bytes){int n=await source.ReadAsync(buffer.AsMemory(0,(int)Math.Min(buffer.Length,bytes-offset)),ct);if(n==0)throw new IOException("Truncated peer copy");await destination.WriteAsync(buffer.AsMemory(0,n),ct);offset+=n;progress?.Invoke(offset,bytes);}
                }
                await destination.FlushAsync(ct);destination.Flush(true);destination.Position=0;
                if(destination.Length!=bytes||!Convert.ToHexString(await SHA256.HashDataAsync(destination,ct)).Equals(file.Sha256,StringComparison.OrdinalIgnoreCase)){
                    // A corrupt prefix cannot be retried as a successful resume.
                    // Keep the failed bytes outside the library, reset only this
                    // exact owned partial on the next explicit attempt.
                    destination.SetLength(0);destination.Flush(true);throw new SyncProtocolException("asset-hash-mismatch");
                }
            }
            ct.ThrowIfCancellationRequested();PeerCopyResult result;
            if(file.Document!=Guid.Empty){
                var existing=await services.Documents.GetAsync(file.Document,ct);
                if(existing.Success&&existing.Value!.Revisions.Any(r=>r.Id==file.Revision&&r.Sha256.Equals(file.Sha256,StringComparison.OrdinalIgnoreCase)&&r.Bytes==bytes)){
                    var attached=await services.Documents.AttachPeerFileAsync(file,stage,action=>Trust.CommitAsync(lease,action,ct),ct);if(!attached.Success)throw new SyncProtocolException(attached.Error!.Code);result=new("documents",file.Document);
                }else{
                    throw new SyncProtocolException("document-metadata-required");
                }
            }else{
                string path=DownloadPaths.Safe(services.Media.RootPath,"Получено/"+file.Sha256+"."+file.Format.ToLowerInvariant());
                await PublishVerified(stage,path,file.Sha256,bytes,ct,action=>Trust.CommitAsync(lease,action,ct));
                var refreshed=await services.Videos.RefreshAsync(true,ct);if(!refreshed.Success)throw new SyncProtocolException(refreshed.Error!.Code);
                var snapshot=await services.Videos.ReadAsync(ct);if(!snapshot.Success)throw new SyncProtocolException(snapshot.Error!.Code);
                var video=snapshot.Value!.Videos.FirstOrDefault(v=>v.Sha256.Equals(file.Sha256,StringComparison.OrdinalIgnoreCase)&&v.Availability=="available")??throw new SyncProtocolException("copy-not-indexed");
                if(!video.Manual&&!string.IsNullOrWhiteSpace(file.Name)){
                    var updated=await services.Videos.UpdateAsync(video.Id,video.Version,video.Metadata with{Title=file.Name},false,ct);if(!updated.Success)throw new SyncProtocolException(updated.Error!.Code);
                }
                result=new("media",video.Id);
            }
            // Publication is complete and independently re-openable. Only this
            // verified, locked-by-this-operation staging path may be removed.
            File.Delete(stage);Notify();return result;
        }finally{copies.Release();}
    }
    internal static async Task PublishVerified(string source,string destination,string hash,long bytes,CancellationToken ct,Func<Action,Task>? commit=null){
        DownloadPaths.CheckLinks(source);DownloadPaths.CheckLinks(destination);Directory.CreateDirectory(Path.GetDirectoryName(destination)!);DownloadPaths.CheckLinks(destination);
        if(File.Exists(destination)){
            await using var existing=new FileStream(destination,FileMode.Open,FileAccess.Read,FileShare.Read,1024*1024,FileOptions.Asynchronous);
            if(existing.Length!=bytes||!Convert.ToHexString(await SHA256.HashDataAsync(existing,ct)).Equals(hash,StringComparison.OrdinalIgnoreCase))throw new SyncProtocolException("destination-conflict");return;
        }
        string writing=Path.Combine(Path.GetDirectoryName(destination)!,".peer-"+Guid.NewGuid().ToString("N")+".writing");bool created=false;
        try{
            await using(var input=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read,1024*1024,FileOptions.Asynchronous))
            await using(var output=new FileStream(writing,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,1024*1024,FileOptions.Asynchronous)){
                created=true;await input.CopyToAsync(output,ct);await output.FlushAsync(ct);output.Flush(true);output.Position=0;
                if(output.Length!=bytes||!Convert.ToHexString(await SHA256.HashDataAsync(output,ct)).Equals(hash,StringComparison.OrdinalIgnoreCase))throw new SyncProtocolException("asset-hash-mismatch");
            }
            ct.ThrowIfCancellationRequested();DownloadPaths.CheckLinks(destination);if(commit==null)File.Move(writing,destination,false);else await commit(()=>File.Move(writing,destination,false));
        }finally{if(created&&File.Exists(writing))File.Delete(writing);}
    }
}
public sealed partial class DocumentLibrary {
    internal ValueTask<Result<bool>> AttachPeerFileAsync(PeerFile file,string source,Func<Action,Task> commit,CancellationToken ct)=>Run<bool>(async token=>{
        var item=Find(file.Document);var revision=item.Revisions.SingleOrDefault(r=>r.Id==file.Revision)??throw new FileNotFoundException();
        if(!revision.Hash.Equals(file.Sha256,StringComparison.OrdinalIgnoreCase)||revision.Bytes!=SyncWire.Counter(file.Bytes,true)||item.Format!=file.Format)throw new InvalidDataException("Revision manifest mismatch");
        await VerifyFile(source,revision,token);await PeerNode.PublishVerified(source,PathFor(item,revision),revision.Hash,revision.Bytes,token,commit);return Result<bool>.Ok(true);
    },ct);
}
