using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure;
using MediaHub.Infrastructure.Downloads;

// Interactive QA driver: calls production APIs, never exposes a production HTTP
// admin route. Invitations live only in its redirected pipe, not in evidence logs.
static class DesktopPeerAgent {
    static readonly JsonSerializerOptions Json=new(){PropertyNameCaseInsensitive=true};
    public static async Task Run(string root,string address,bool qualification){
        Console.InputEncoding=new System.Text.UTF8Encoding(false);Console.OutputEncoding=new System.Text.UTF8Encoding(false);
        Directory.CreateDirectory(root);
        await using var profile=new SqliteProfile(Path.Combine(root,"profile"));
        if(OperatingSystem.IsLinux())await profile.WriteAsync("host","peer-ports","{\"Data\":24441,\"Pair\":24442}");
        var identity=await DesktopPeerIdentity.OpenAsync(profile.DirectoryPath);
        await using var downloads=await DownloadManager.OpenAsync(profile);
        var media=new MediaDirectory(Path.Combine(root,"Media"),downloads);Directory.CreateDirectory(media.RootPath);
        await using var videos=await VideoLibrary.OpenAsync(profile,media,downloads,new LocalMediaImport(media,profile));
        await using var documents=new DocumentLibrary(profile,Path.Combine(root,"Documents"));
        var local=address=="auto"?PeerNode.LanAddress()??throw new InvalidOperationException("No private desktop interface"):IPAddress.Parse(address);
        await using var node=qualification?await PeerNode.OpenForQualificationAsync(profile,identity,"QA "+Environment.OSVersion.Platform,local,new(videos,media,documents,downloads)):
            await PeerNode.OpenAsync(profile,identity,"QA "+Environment.OSVersion.Platform,local,new(videos,media,documents,downloads));
        Output(new{ready=true,state=node.State,roots=await node.OwnRootsAsync()});
        try{
            string? line;
            while((line=await Console.In.ReadLineAsync())!=null){
                try{
                    using var request=JsonDocument.Parse(line);var r=request.RootElement;
                    string op=r.GetProperty("op").GetString()!;
                    if(op=="quit")break;
                    Guid Id(string name="peer")=>r.GetProperty(name).GetGuid();
                    string Text(string name)=>r.GetProperty(name).GetString()!;
                    T Value<T>(string name)=>r.GetProperty(name).Deserialize<T>(Json)!;
                    object? result;
                    switch(op){
                        case "state":result=new{state=node.State,peers=await node.ReadAsync(),exchanges=node.ExchangeStates,roots=await node.OwnRootsAsync()};break;
                        case "invite":result=(await node.InviteAsync()).Encode();break;
                        case "claim":result=await node.ClaimAsync(Text("invitation"),Value<PeerGrants>("grants"));break;
                        case "refresh-claim":result=await node.RefreshClaimAsync(Id());break;
                        case "confirm":result=await node.ConfirmAsync(Id(),Value<PeerGrants>("offered"),Value<PeerGrants>("accepted"));break;
                        case "endpoint":await node.SetEndpointAsync(Id(),Text("endpoint"));result=true;break;
                        case "grants":await node.SetGrantsAsync(Id(),Value<PeerGrants>("grants"));result=true;break;
                        case "revoke":await node.RevokeAsync(Id());result=true;break;
                        case "automatic":node.SetAutomatic(r.GetProperty("enabled").GetBoolean());result=true;break;
                        case "exchange":await node.ExchangeAsync(Id());result=true;break;
                        case "publish":result=await profile.PublishSyncAsync(Text("dataset"),Text("kind"),Text("entity"),r.GetProperty("payload"));break;
                        case "registers":result=await profile.ReadSyncRegistersAsync(Text("dataset"));break;
                        case "resolve":{
                            var reg=(await profile.ReadSyncRegistersAsync(Text("dataset"))).Single(x=>x.Kind==Text("kind")&&x.EntityId==Text("entity"));
                            await profile.ResolveSyncConflictAsync(reg.Dataset,reg.Kind,reg.EntityId,SqliteProfile.ConflictVersion(reg.Heads),Id("choice"),default);result=true;break;
                        }
                        case "scan":result=await videos.RefreshAsync(true,default);break;
                        case "library":result=await videos.ReadAsync(default);break;
                        case "files":result=await node.RemoteFilesAsync(Id(),Text("root"));break;
                        case "copy":{
                            using var cancel=new CancellationTokenSource();long first=-1,last=0;long cancelAfter=r.TryGetProperty("cancelAfter",out var v)?v.GetInt64():long.MaxValue;
                            try{var copied=await node.CopyAsync(Id(),Value<PeerFile>("file"),(n,total)=>{if(first<0)first=n;last=n;if(n>=cancelAfter)cancel.Cancel();},cancel.Token);result=new{copied,first,last};}
                            catch(OperationCanceledException){result=new{cancelled=true,first,last};}break;
                        }
                        case "stream":{
                            await using var stream=await node.OpenAssetAsync(Id(),Value<PeerFile>("file"));stream.Position=r.GetProperty("offset").GetInt64();var bytes=new byte[r.GetProperty("length").GetInt32()];await stream.ReadExactlyAsync(bytes);result=new{sha256=Convert.ToHexString(SHA256.HashData(bytes)),position=stream.Position};break;
                        }
                        case "prepare":result=await node.PrepareRemoteAsync(Id(),Text("address"));break;
                        case "plan":result=await node.PlanRemoteAsync(Id(),Id("draft"),Value<string[]>("files"));break;
                        case "enqueue":result=await node.EnqueueRemoteAsync(Id(),Value<PeerEnqueueRequest>("command"));break;
                        case "control":result=await node.ControlRemoteAsync(Id(),Value<PeerControlRequest>("command"));break;
                        case "receipt":result=await node.RemoteReceiptAsync(Id(),Id("command"));break;
                        case "jobs":result=await node.RemoteJobsAsync(Id());break;
                        case "import-document":{
                            await using var input=File.OpenRead(Text("path"));var candidate=Ok(await documents.StageImportAsync(Path.GetFileName(Text("path")),input,default));result=Ok(await documents.ImportAsync(candidate.Id,candidate.Digest,default));break;
                        }
                        case "documents":result=Ok(await documents.ListAsync(default));break;
                        case "pdf-edit":{
                            var doc=Ok(await documents.GetAsync(Id("document"),default));result=Ok(await documents.SavePdfAsync(new(Guid.NewGuid(),doc.Version),doc.Id,Id("basis"),[new("note",0,null,Text("text"),.2,.2,.04,.04)],true,null,default));break;
                        }
                        case "document-read":{
                            var doc=Ok(await documents.GetAsync(Id("document"),default));var page=Ok(await documents.ReadAsync(doc.Id,Id("revision"),0,800,null,default));result=new{page.Sections,pixels=page.Raster?.Bgra.Length,words=page.Words.Count};break;
                        }
                        case "backup":await profile.BackupAsync();result=true;break;
                        case "shell":await profile.WriteAsync("host","shell",r.GetProperty("payload").GetRawText());result=true;break;
                        default:throw new ArgumentException("Unknown QA command");
                    }
                    Output(new{ok=true,value=result});
                }catch(Exception e)when(e is not OutOfMemoryException){Output(new{ok=false,error=e is SyncProtocolException se?se.Code:e.GetType().Name,detail=e.Message});}
            }
        }finally{if(OperatingSystem.IsWindows()&&Environment.GetEnvironmentVariable("MEDIAHUB_QA_DELETE_IDENTITY")=="1")identity.DeleteOwnedWindowsKey();}
    }
    static T Ok<T>(Result<T> result)=>result.Success?result.Value!:throw new InvalidOperationException(result.Error!.Code);
    static void Output(object value){Console.WriteLine(JsonSerializer.Serialize(value));Console.Out.Flush();}
}
