using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using MediaHub.Application.Contracts;
using MonoTorrent;
using MonoTorrent.Client;
namespace MediaHub.Infrastructure.Downloads;

public sealed partial class DownloadManager {
    async Task WorkAsync(){
        var tasks=new List<Task>();
        try{while(!stopping.IsCancellationRequested){
            await gate.WaitAsync();try{
                tasks.RemoveAll(t=>t.IsCompleted);
                foreach(var job in state.Jobs.Where(j=>executionAllowed&&j.Status==JobState.Queued&&!running.ContainsKey(j.Id)).Take(Math.Max(0,state.Limits.Active-running.Count)).ToArray()){
                    var cancellation=CancellationTokenSource.CreateLinkedTokenSource(stopping.Token);running[job.Id]=cancellation;
                    tasks.Add(RunAsync(job,cancellation));
                }
            }finally{gate.Release();}
            await Task.Delay(500,stopping.Token);
        }}catch(OperationCanceledException)when(stopping.IsCancellationRequested){}
        await Task.WhenAll(tasks);
    }
    async Task UpdateAsync(Guid id,Func<Stored,Stored> update){await gate.WaitAsync();try{var i=state.Jobs.FindIndex(j=>j.Id==id);state.Jobs[i]=update(state.Jobs[i]);await SaveAsync();}finally{gate.Release();}Changed?.Invoke();}
    async Task ProgressAsync(Guid id,long received)=>await UpdateAsync(id,j=>j with{Received=Math.Clamp(received,0,j.Total)});
    async Task<DownloadLimits> ReadLimitsAsync(){await gate.WaitAsync();try{return state.Limits with{DownloadKiB=state.Limits.DownloadKiB==0?0:Math.Max(1,state.Limits.DownloadKiB/Math.Max(1,running.Count)),UploadKiB=Math.Max(1,state.Limits.UploadKiB/Math.Max(1,running.Count))};}finally{gate.Release();}}
    async Task RunAsync(Stored job,CancellationTokenSource cancellation){
        await Task.Yield();var ct=cancellation.Token;string root;
        try{
            await gate.WaitAsync(ct);try{root=state.Roots[job.Root];}finally{gate.Release();}
            ct.ThrowIfCancellationRequested();DownloadPaths.CheckLinks(root);if(!Directory.Exists(root))throw new DirectoryNotFoundException();
            var stage=DownloadPaths.Safe(root,".mediahub-"+job.Id.ToString("N")+".partial");var final=DownloadPaths.Safe(root,"MediaHub-"+job.Id.ToString("N"));
            if(Directory.Exists(final)){await VerifyReceiptAsync(job,final,ct);await UpdateAsync(job.Id,j=>j with{Status=JobState.Completed,Received=j.Total,Revision=j.Revision+1,Error=null});return;}
            Directory.CreateDirectory(stage);DownloadPaths.CheckLinks(stage);
            long existing=job.Torrent==null?new System.IO.FileInfo(Path.Combine(stage,"payload.partial")).Exists?new System.IO.FileInfo(Path.Combine(stage,"payload.partial")).Length:0:job.Received;
            if(DownloadPaths.Free(root)<Math.Max(0,job.Total-existing)+64*1024*1024)throw new IOException("No space");
            await UpdateAsync(job.Id,j=>j with{Status=JobState.Downloading,Revision=j.Revision+1,Error=null});
            if(job.Torrent==null)await HttpAsync(job,stage,ct);else await TorrentAsync(job,stage,ct);
            ct.ThrowIfCancellationRequested();await FinishAsync(job,stage,final,ct);
        }catch(OperationCanceledException)when(ct.IsCancellationRequested){await UpdateAsync(job.Id,j=>j with{Status=j.Status==JobState.Cancelling?JobState.Cancelled:j.Status!=JobState.Pausing&&(!executionAllowed||stopping.IsCancellationRequested)?JobState.Queued:JobState.Paused,Revision=j.Revision+1,Error=null});}
        catch(Exception error)when(error is not OutOfMemoryException){
            TransferFailed?.Invoke(error);var fault=Failure<bool>(error is OperationCanceledException?new HttpRequestException("Transfer timed out",error):error).Error!;await UpdateAsync(job.Id,j=>j.Status is JobState.Cancelling or JobState.Pausing?j with{Status=j.Status==JobState.Cancelling?JobState.Cancelled:JobState.Paused,Revision=j.Revision+1}:j with{Status=fault.Code=="waiting-storage"?JobState.WaitingStorage:fault.Retryable?JobState.WaitingNetwork:JobState.Failed,Error=fault,Revision=j.Revision+1});
        }finally{await gate.WaitAsync();try{running.Remove(job.Id);}finally{gate.Release();}cancellation.Dispose();Changed?.Invoke();}
    }
    async Task HttpAsync(Stored job,string stage,CancellationToken ct){
        var path=DownloadPaths.Safe(stage,"payload.partial");var file=job.Files.Single();var ready=DownloadPaths.Safe(stage,file.Name);
        if(File.Exists(ready)&&!File.Exists(path))File.Move(ready,path);
        await using(var output=new FileStream(path,FileMode.OpenOrCreate,FileAccess.Write,FileShare.None,65536,true)){
            long offset=output.Length;if(offset>job.Total||job.Validator==null){output.SetLength(0);offset=0;}
            if(offset<job.Total){
                using var response=await http.SendAsync(new Uri(job.Address),HttpMethod.Get,offset,job.Validator,ct);response.EnsureSuccessStatusCode();
                if(response.Content.Headers.ContentEncoding.Count>0)throw new InvalidDataException("Encoded payload unsupported");
                var validator=DownloadHttp.Validator(response);if(job.Validator!=null&&validator!=job.Validator){output.SetLength(0);throw new InvalidDataException("Remote validator changed; create a new plan");}
                if(offset>0&&response.StatusCode==HttpStatusCode.OK){offset=0;output.SetLength(0);}
                if(response.StatusCode==HttpStatusCode.PartialContent){var range=response.Content.Headers.ContentRange;if(range?.From!=offset||range.Length!=job.Total||range.To!=job.Total-1)throw new InvalidDataException("Invalid range response");}
                else if(response.StatusCode!=HttpStatusCode.OK)throw new HttpRequestException("Unexpected HTTP status");
                if(response.Content.Headers.ContentLength!=job.Total-offset)throw new InvalidDataException("Remote length changed");
                output.Position=offset;using var input=await response.Content.ReadAsStreamAsync(ct);var buffer=new byte[16384];var report=Stopwatch.StartNew();
                while(offset<job.Total){
                    using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);deadline.CancelAfter(TimeSpan.FromSeconds(30));
                    var n=await input.ReadAsync(buffer.AsMemory(0,(int)Math.Min(buffer.Length,job.Total-offset)),deadline.Token);if(n==0)throw new HttpRequestException("Incomplete HTTP body");
                    DownloadPaths.CheckLinks(stage);await output.WriteAsync(buffer.AsMemory(0,n),ct);offset+=n;await bandwidth.Down.WaitAsync(n,ct);
                    if(report.ElapsedMilliseconds>1000){await ProgressAsync(job.Id,offset);report.Restart();}
                }
            }
            await output.FlushAsync(ct);output.Flush(true);
        }
        File.Move(path,ready,false);await ProgressAsync(job.Id,job.Total);
    }
    async Task TorrentAsync(Stored job,string stage,CancellationToken ct){
        var meta=DownloadPaths.Safe(profile.DirectoryPath,"downloads/metainfo/"+job.Torrent);var bytes=await File.ReadAllBytesAsync(meta,ct);
        if(Convert.ToHexString(SHA256.HashData(bytes))+".torrent"!=job.Torrent)throw new InvalidDataException("Metainfo hash mismatch");
        TorrentEnvelope.Validate(bytes);var torrent=await Torrent.LoadAsync(bytes);ValidateTorrent(torrent);
        var cache=DownloadPaths.Safe(profile.DirectoryPath,"downloads/resume/"+job.Id.ToString("N"));Directory.CreateDirectory(cache);
        var engineState=DownloadPaths.Safe(cache,"engine.state");
        if(File.Exists(engineState)&&new System.IO.FileInfo(engineState).Length>4*1024*1024)throw new InvalidDataException("Engine state size limit");
        using var engine=File.Exists(engineState)?await ClientEngine.RestoreStateAsync(await File.ReadAllBytesAsync(engineState,ct),bandwidth.Factories()):new ClientEngine(TorrentSettingsFactory?.Invoke(cache)??new EngineSettingsBuilder{CacheDirectory=cache,AllowPortForwarding=false,AllowLocalPeerDiscovery=false,AutoSaveLoadDhtCache=false,AutoSaveLoadFastResume=true,FastResumeMode=FastResumeMode.Accurate,UsePartialFiles=false,ListenEndPoints=new(){["ipv4"]=new(System.Net.IPAddress.Any,0)},DhtEndPoint=new(System.Net.IPAddress.Any,0)}.ToSettings(),bandwidth.Factories());
        if(engine.Torrents.Count>1||Path.GetFullPath(engine.Settings.CacheDirectory)!=Path.GetFullPath(cache))throw new InvalidDataException("Foreign engine state");
        var manager=engine.Torrents.SingleOrDefault()??await engine.AddAsync(torrent,stage,new TorrentSettingsBuilder{CreateContainingDirectory=false}.ToSettings());
        if(!manager.InfoHashes.Equals(torrent.InfoHashes)||Path.GetFullPath(manager.SavePath)!=Path.GetFullPath(stage))throw new InvalidDataException("Engine state does not match job");
        try{
            for(int i=0;i<manager.Files.Count;i++){
                var f=manager.Files[i];if(Path.GetFullPath(f.FullPath)!=DownloadPaths.Safe(stage,f.Path))throw new InvalidDataException("Unexpected torrent file mapping");
                await manager.SetFilePriorityAsync(f,job.Selected.Contains(i.ToString())?Priority.Normal:Priority.DoNotDownload);
            }
            var selected=manager.Files.Where((f,i)=>job.Selected.Contains(i.ToString())).ToArray();
            await engine.UpdateSettingsAsync(new EngineSettingsBuilder(engine.Settings){MaximumDownloadRate=0,MaximumUploadRate=0}.ToSettings());
            await manager.UpdateSettingsAsync(new TorrentSettingsBuilder(manager.Settings){MaximumDownloadRate=0,MaximumUploadRate=0}.ToSettings());
            await manager.StartAsync();if(TorrentStarted!=null)await TorrentStarted(manager);
            var lastProgress=Stopwatch.StartNew();long lastBytes=-1;
            while(!selected.All(f=>f.BitField.AllTrue)){
                ct.ThrowIfCancellationRequested();DownloadPaths.CheckLinks(stage);
                if(manager.State==TorrentState.Error)throw new IOException("Torrent engine IO error");
                long received=selected.Sum(f=>(long)(f.Length*f.BitField.PercentComplete/100));
                if(received!=lastBytes){lastBytes=received;lastProgress.Restart();}
                if(lastProgress.Elapsed>TimeSpan.FromMinutes(2))throw new HttpRequestException("No torrent peers or network");
                if(DownloadPaths.Free(stage)<64*1024*1024)throw new IOException("No space");

                await ProgressAsync(job.Id,received);await Task.Delay(1000,ct);
            }
        }finally{
            await manager.StopAsync().WaitAsync(TimeSpan.FromSeconds(20));
            var snapshot=await engine.SaveStateAsync();var temporary=DownloadPaths.Safe(cache,"engine.state.tmp");await File.WriteAllBytesAsync(temporary,snapshot);File.Move(temporary,engineState,true);
        }
        // Discard only engine-created skipped files in this job's private staging root.
        foreach(var f in job.Files.Where(f=>!job.Selected.Contains(f.Id))){var path=DownloadPaths.Safe(stage,f.Name);if(File.Exists(path))File.Delete(path);}
        await ProgressAsync(job.Id,job.Total);
    }
    sealed record Receipt(Guid Job,Dictionary<string,string> Hashes);
    async Task FinishAsync(Stored job,string stage,string final,CancellationToken ct){
        await UpdateAsync(job.Id,j=>j.Status is JobState.Cancelling or JobState.Pausing?throw new OperationCanceledException(ct):j with{Status=JobState.Finalizing,Revision=j.Revision+1});
        var hashes=new Dictionary<string,string>();
        foreach(var file in job.Files.Where(f=>job.Selected.Contains(f.Id))){
            var path=DownloadPaths.Safe(stage,file.Name);await using var data=File.OpenRead(path);if(data.Length!=file.Bytes)throw new InvalidDataException("File length verification failed");hashes[file.Id]=Convert.ToHexString(await SHA256.HashDataAsync(data,ct));
        }
        var marker=DownloadPaths.Safe(stage,".mediahub-receipt-"+job.Id.ToString("N")+".json");await File.WriteAllTextAsync(marker,JsonSerializer.Serialize(new Receipt(job.Id,hashes)),ct);
        await gate.WaitAsync(ct);try{
            ct.ThrowIfCancellationRequested();DownloadPaths.CheckLinks(stage);DownloadPaths.CheckLinks(final);Directory.Move(stage,final);
            int i=state.Jobs.FindIndex(j=>j.Id==job.Id);state.Jobs[i]=state.Jobs[i] with{Status=JobState.Completed,Received=job.Total,Revision=state.Jobs[i].Revision+1,Error=null};await SaveAsync();
        }finally{gate.Release();}Changed?.Invoke();
    }
    static async Task VerifyReceiptAsync(Stored job,string final,CancellationToken ct){
        var marker=DownloadPaths.Safe(final,".mediahub-receipt-"+job.Id.ToString("N")+".json");
        if(new System.IO.FileInfo(marker).Length>1024*1024)throw new InvalidDataException("Invalid completion receipt");var receipt=JsonSerializer.Deserialize<Receipt>(await File.ReadAllTextAsync(marker,ct));
        if(receipt?.Job!=job.Id)throw new InvalidDataException("Foreign completed directory");
        foreach(var file in job.Files.Where(f=>job.Selected.Contains(f.Id))){await using var data=File.OpenRead(DownloadPaths.Safe(final,file.Name));if(data.Length!=file.Bytes||!receipt.Hashes.TryGetValue(file.Id,out var hash)||hash!=Convert.ToHexString(await SHA256.HashDataAsync(data,ct)))throw new InvalidDataException("Completed file changed");}
    }
}
