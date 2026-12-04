using System.Globalization;
using System.Text.Json;
using MediaHub.Infrastructure.Downloads;
namespace MediaHub.Infrastructure;

public sealed record PeerRoot(string Id,string Name,string Kind);
public sealed record PeerFile(string Root,string Sha256,string Bytes,string Name,string Format,Guid Document=default,Guid Revision=default);
public sealed record PeerFilePage(PeerFile[] Files,string? Cursor);
public sealed record PeerHostServices(VideoLibrary Videos,MediaDirectory Media,DocumentLibrary Documents,DownloadManager Downloads,Action? RemoteDownloadStarted=null);
internal sealed record PeerLocalFile(PeerFile Info,string Path,long Modified);

internal sealed class PeerFiles(SqliteProfile profile,PeerTrustStore trust,PeerHostServices services) : IDisposable {
    sealed record RootIds(Guid Media,Guid Documents);
    readonly PeerCursorCodec cursors=new();
    readonly SemaphoreSlim rootGate=new(1,1);
    RootIds? ids;
    public async Task<PeerRoot[]> Roots(CancellationToken ct){
        await rootGate.WaitAsync(ct);try{
        if(ids==null){var json=await profile.ReadAsync("host","peer-roots",ct);ids=json==null?new(Guid.NewGuid(),Guid.NewGuid()):JsonSerializer.Deserialize<RootIds>(json)??throw new InvalidDataException("Invalid peer roots");if(ids.Media==Guid.Empty||ids.Documents==Guid.Empty||ids.Media==ids.Documents)throw new InvalidDataException("Invalid peer roots");if(json==null)await profile.WriteAsync("host","peer-roots",JsonSerializer.Serialize(ids),ct);}
        return [new(ids.Media.ToString("N"),"Видео","media"),new(ids.Documents.ToString("N"),"Документы","documents")];
        }finally{rootGate.Release();}
    }
    async Task<PeerLocalFile[]> Files(string root,CancellationToken ct){
        var known=await Roots(ct);var kind=known.SingleOrDefault(r=>r.Id==root)?.Kind??throw new SyncProtocolException("not-found");
        return kind=="media"?await services.Videos.PeerFilesAsync(root,ct):await services.Documents.PeerFilesAsync(root,ct);
    }
    public async Task<PeerHttpResponse> HandleAsync(PeerHttpRequest request,CancellationToken ct){
        var query=PeerDataApi.Query(request.Target);
        if(!query.TryGetValue("root",out var root)||!Guid.TryParseExact(root,"N",out var rootId)||rootId==Guid.Empty)throw new SyncProtocolException("invalid-root");
        if(request.Method=="GET"&&request.Target.StartsWith("/peer/v1/library?",StringComparison.Ordinal)){
            if(query.Keys.Any(k=>k is not ("root" or "cursor")))throw new SyncProtocolException("invalid-query");
            var lease=await trust.AuthorizeAsync(request.RemoteSpki,g=>g.BrowseRoots.Contains(root),ct);using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct,lease.Revoked);
            long after=query.TryGetValue("cursor",out var token)?cursors.Decode(token,lease,"files:"+root).After:0;
            var files=await Files(root,stop.Token);if(after>files.Length)throw new SyncProtocolException("resync-required");
            var page=files.Skip((int)after).Take(128).Select(f=>f.Info).ToArray();after+=page.Length;
            string? next=after<files.Length?cursors.Encode(new(lease.Peer.DeviceId,request.RemoteSpki,lease.Peer.Version,"files:"+root,after,Guid.Empty,DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds())):null;
            return PeerHttpResponse.Json(200,new PeerFilePage(page,next)) with{Revoked=lease.Revoked};
        }
        if(request.Method!="GET"||!request.Target.StartsWith("/peer/v1/assets/",StringComparison.Ordinal)||query.Keys.Any(k=>k!="root"))throw new SyncProtocolException("not-found");
        string hash=request.Target[16..request.Target.IndexOf('?')];
        if(hash.Length!=64||!hash.All(char.IsAsciiHexDigit))throw new SyncProtocolException("invalid-asset");
        var access=await trust.AuthorizeAsync(request.RemoteSpki,g=>g.ReadRoots.Contains(root),ct);using var lifetime=CancellationTokenSource.CreateLinkedTokenSource(ct,access.Revoked);
        var file=(await Files(root,lifetime.Token)).FirstOrDefault(f=>f.Info.Sha256.Equals(hash,StringComparison.OrdinalIgnoreCase))??throw new SyncProtocolException("not-found");
        DownloadPaths.CheckLinks(file.Path);
        var stream=new FileStream(file.Path,FileMode.Open,FileAccess.Read,FileShare.Read,1024*1024,FileOptions.Asynchronous|FileOptions.RandomAccess);
        try{
            long size=SyncWire.Counter(file.Info.Bytes,true);
            if(stream.Length!=size||File.GetLastWriteTimeUtc(file.Path).Ticks!=file.Modified)throw new SyncProtocolException("asset-changed");
            if(file.Info.Document!=Guid.Empty&&!Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(stream,lifetime.Token)).Equals(file.Info.Sha256,StringComparison.OrdinalIgnoreCase))throw new SyncProtocolException("asset-changed");
            long start=0,end=size-1;int status=200;
            if(request.Headers.TryGetValue("Range",out var range)&&(!request.Headers.TryGetValue("If-Range",out var validator)||validator=="\""+file.Info.Sha256+"\"")){
                (start,end)=Range(range,size);status=206;
            }
            lifetime.Token.ThrowIfCancellationRequested();
            return new PeerHttpResponse(status,[],access.Revoked){File=new(stream,start,end-start+1,size,file.Info.Sha256,root)};
        }catch{await stream.DisposeAsync();throw;}
    }
    static (long Start,long End) Range(string value,long size){
        if(!value.StartsWith("bytes=",StringComparison.Ordinal)||value.Contains(',')||size<=0)throw new SyncProtocolException("range-not-satisfiable");
        var parts=value[6..].Split('-');if(parts.Length!=2)throw new SyncProtocolException("range-not-satisfiable");
        static long Number(string s)=>long.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out var n)&&n>=0&&n.ToString(CultureInfo.InvariantCulture)==s?n:throw new SyncProtocolException("range-not-satisfiable");
        if(parts[0].Length==0){long suffix=Number(parts[1]);if(suffix==0)throw new SyncProtocolException("range-not-satisfiable");return(Math.Max(0,size-suffix),size-1);}
        long start=Number(parts[0]),end=parts[1].Length==0?size-1:Math.Min(size-1,Number(parts[1]));
        if(start>=size||end<start)throw new SyncProtocolException("range-not-satisfiable");return(start,end);
    }
    public void Dispose()=>cursors.Dispose();
}

public sealed partial class VideoLibrary {
    internal async Task<PeerLocalFile[]> PeerFilesAsync(string root,CancellationToken ct){
        await gate.WaitAsync(ct);try{
            return state.Rows.Where(r=>r.Availability=="available"&&r.Hash.Length==64&&JournalPaths.Inside(r.Path,media.RootPath)&&File.Exists(r.Path))
                .OrderBy(r=>r.Id).Select(r=>new PeerLocalFile(new(root,r.Hash,r.Bytes.ToString(CultureInfo.InvariantCulture),r.Metadata.Title,Path.GetExtension(r.Path).TrimStart('.').ToLowerInvariant()),r.Path,r.Modified)).ToArray();
        }finally{gate.Release();}
    }
}
public sealed partial class DocumentLibrary {
    internal async Task<PeerLocalFile[]> PeerFilesAsync(string root,CancellationToken ct){
        await gate.WaitAsync(ct);try{
            await Load(ct);
            return state.Items.OrderBy(i=>i.Id).SelectMany(i=>i.Revisions.OrderBy(r=>r.Id).Select(r=>(Item:i,Revision:r,Path:PathFor(i,r))))
                .Where(x=>File.Exists(x.Path)).Select(x=>new PeerLocalFile(new(root,x.Revision.Hash,x.Revision.Bytes.ToString(CultureInfo.InvariantCulture),x.Item.Title,x.Item.Format,x.Item.Id,x.Revision.Id),x.Path,File.GetLastWriteTimeUtc(x.Path).Ticks)).ToArray();
        }finally{gate.Release();}
    }
}
