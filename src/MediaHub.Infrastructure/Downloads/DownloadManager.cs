using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MediaHub.Application.Contracts;
using MonoTorrent;
namespace MediaHub.Infrastructure.Downloads;

// Host service: the durable queue outlives individual extension generations.
public sealed partial class DownloadManager : IDownloadWorkspace,IAsyncDisposable {
    readonly SqliteProfile profile;
    readonly DownloadHttp http;
    readonly TransferBandwidth bandwidth=new();
    readonly SemaphoreSlim gate=new(1,1);
    readonly SemaphoreSlim preparing=new(2,2);
    readonly CancellationTokenSource stopping=new();
    readonly Dictionary<Guid,Prepared> drafts=[];
    readonly Dictionary<Guid,Planned> plans=[];
    State state=new();Task worker=Task.CompletedTask;
    readonly Dictionary<Guid,CancellationTokenSource> running=[];
    internal Func<string,MonoTorrent.Client.EngineSettings>? TorrentSettingsFactory;
    internal Func<MonoTorrent.Client.TorrentManager,Task>? TorrentStarted;
    public event Action? Changed;
    volatile bool executionAllowed=true;
    internal event Action<Exception>? TransferFailed;
    sealed record Prepared(DownloadDraft Draft,string Address,string? Torrent,string? Validator,long Total,DateTimeOffset Expires);
    sealed record Planned(DownloadPlan Plan,Prepared Prepared,string[] Selected,Guid Root);
    internal sealed record Stored(Guid Id,string Title,string Address,string? Torrent,string? Validator,long Total,string[] Selected,DownloadFile[] Files,Guid Root,JobState Status=JobState.Queued,long Received=0,long Revision=1,Fault? Error=null,string? Sha256=null);
    sealed record CommandReceipt(Guid Job,Guid Plan,string Digest);
    sealed class State {public Dictionary<Guid,string> Roots {get;set;}=[];public List<Stored> Jobs {get;set;}=[];public Dictionary<Guid,CommandReceipt> Receipts {get;set;}=[];public Dictionary<string,PeerCommandReceipt> PeerReceipts {get;set;}=[];public DownloadLimits Limits {get;set;}=new();}
    DownloadManager(SqliteProfile profile,DownloadHttp http){this.profile=profile;this.http=http;}
    public static Task<DownloadManager> OpenAsync(SqliteProfile profile)=>OpenAsync(profile,new DownloadHttp());
    internal static async Task<DownloadManager> OpenAsync(SqliteProfile profile,DownloadHttp http,Func<string,MonoTorrent.Client.EngineSettings>? torrentSettings=null,Func<MonoTorrent.Client.TorrentManager,Task>? torrentStarted=null,bool startSuspended=false){
        var service=new DownloadManager(profile,http){TorrentSettingsFactory=torrentSettings,TorrentStarted=torrentStarted,executionAllowed=!startSuspended};var json=await profile.ReadDownloadsAsync();
        if(json!=null)service.state=JsonSerializer.Deserialize<State>(json)??throw new InvalidDataException("Invalid download state");
        if(service.state.Jobs.Count>100||service.state.Roots.Count>100||service.state.Receipts.Count>1000||service.state.PeerReceipts.Count>1000)throw new InvalidDataException("Download quota");
        for(int i=0;i<service.state.Jobs.Count;i++){var job=service.state.Jobs[i];if(job.Status is JobState.Downloading or JobState.Resolving or JobState.Finalizing or JobState.Pausing or JobState.Cancelling)service.state.Jobs[i]=job with{Status=job.Status==JobState.Cancelling?JobState.Cancelled:JobState.Queued,Revision=job.Revision+1};}
        service.bandwidth.Set(service.state.Limits.DownloadKiB,service.state.Limits.UploadKiB);service.worker=Task.Run(service.WorkAsync);return service;
    }
    Task SaveAsync()=>profile.WriteDownloadsAsync(JsonSerializer.Serialize(state));
    // Platform suspension is distinct from the user's persisted Pause command.
    // Android may stop the execution window; verified partial files stay resumable.
    internal async Task SetExecutionAllowedAsync(bool allowed){await gate.WaitAsync();try{executionAllowed=allowed;if(!allowed)foreach(var source in running.Values)source.Cancel();}finally{gate.Release();}}
    static Job Snapshot(Stored job)=>new(job.Id,job.Revision.ToString(),job.Status,job.Received,job.Total,job.Error);
    internal async Task<RootInfo> RegisterRootAsync(string path){
        path=Path.GetFullPath(path);DownloadPaths.CheckLinks(path);if(!Directory.Exists(path))throw new DirectoryNotFoundException();
        await gate.WaitAsync();try{
            var old=state.Roots.FirstOrDefault(p=>string.Equals(p.Value,path,FileSystemPaths.Comparison));var id=old.Key==Guid.Empty?Guid.NewGuid():old.Key;
            if(state.Roots.Count>=100&&!state.Roots.ContainsKey(id))throw new InvalidOperationException("Root quota");state.Roots[id]=path;await SaveAsync();return new(new(id),path,DownloadPaths.Free(path),true);
        }finally{gate.Release();}
    }
    static Result<T> Failure<T>(Exception error,string? preparation=null)=>error switch{
        SyncProtocolException protocol=>Result<T>.Fail(protocol.Code,"Команда не выполнена. Обновите состояние устройства."),
        OperationCanceledException=>Result<T>.Fail("cancelled","Операция отменена.",true),
        InvalidDataException or ArgumentException or FormatException=>Result<T>.Fail("invalid-input","Проверьте ссылку и имена файлов. Нужна публичная HTTPS-ссылка на файл/торрент или magnet:."),
        HttpRequestException {StatusCode:System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.Unauthorized}=>Result<T>.Fail("permission-denied","Сервер запретил скачивание. Ссылки с авторизацией браузера пока не поддерживаются."),
        HttpRequestException {StatusCode:System.Net.HttpStatusCode.NotFound}=>Result<T>.Fail("not-found","Файл по этой ссылке не найден."),
        HttpRequestException {StatusCode:System.Net.HttpStatusCode.MethodNotAllowed or System.Net.HttpStatusCode.NotImplemented}=>Result<T>.Fail("unsupported","Сервер не поддерживает проверку размера через HEAD. Выберите другую прямую ссылку."),
        HttpRequestException or System.Net.Http.HttpIOException or System.Net.Sockets.SocketException=>Result<T>.Fail("network-unavailable","Не удалось получить ответ сервера. Проверьте подключение и повторите разбор ссылки.",true),
        System.Security.Authentication.AuthenticationException=>Result<T>.Fail("tls-failed","Не удалось установить защищённое соединение с сервером. Проверьте дату устройства или выберите другую HTTPS-ссылку.",true),
        IOException when preparation=="metadata"=>Result<T>.Fail("network-read-failed","Не удалось дочитать данные с сервера. Повторите разбор ссылки.",true),
        IOException when preparation=="parse"=>Result<T>.Fail("invalid-torrent","Не удалось прочитать список файлов торрента. Выберите другую .torrent-ссылку."),
        IOException or UnauthorizedAccessException when preparation=="cache"=>Result<T>.Fail("metadata-storage","Не удалось сохранить данные торрента в хранилище приложения. Освободите место и повторите разбор ссылки.",true),
        IOException or UnauthorizedAccessException=>Result<T>.Fail("waiting-storage","Папка недоступна, занята или недостаточно места.",true),
        _=>Result<T>.Fail("network-unavailable","Не удалось получить файл или ответ сервера. Повторите попытку.",true)};
    public async ValueTask<Result<DownloadDraft>> PrepareAsync(DownloadRequest request,CancellationToken cancellation){
        using var lifetime=CancellationTokenSource.CreateLinkedTokenSource(cancellation,stopping.Token);cancellation=lifetime.Token;bool entered=false;
        string preparation="address";
        try{
            await preparing.WaitAsync(cancellation);entered=true;
            if(request.Release!=null||request.OptionId!=null)return Result<DownloadDraft>.Fail("unsupported","Передайте прямую ссылку на торрент/файл или magnet. Встроенных адаптеров сайтов нет.");
            string address=request.Address?.Trim()??"";bool magnet=address.StartsWith("magnet:",StringComparison.OrdinalIgnoreCase);string title="Magnet";
            if(magnet)MagnetResolver.Parse(address);else{address=DownloadHttp.Address(address).AbsoluteUri;title=Uri.UnescapeDataString(new Uri(address).Segments.Last());}
            var uri=new Uri(address);bool torrent=magnet||uri.AbsolutePath.EndsWith(".torrent",StringComparison.OrdinalIgnoreCase);
            preparation="metadata";
            using var descriptor=!magnet&&!torrent?await http.SendAsync(uri,HttpMethod.Head,0,null,cancellation):null;
            if(descriptor!=null){descriptor.EnsureSuccessStatusCode();torrent=DownloadHttp.IsTorrent(descriptor);title=DownloadHttp.FileName(descriptor,title);}
            string? meta=null,validator=null;DownloadFile[] files;long total;
            if(torrent){
                var bytes=magnet?await MagnetResolver.ResolveAsync(address,DownloadPaths.Safe(profile.DirectoryPath,"downloads/magnet/"+Guid.NewGuid().ToString("N")),cancellation):await http.TorrentAsync(uri,cancellation);preparation="parse";TorrentEnvelope.Validate(bytes);var parsed=await Torrent.LoadAsync(bytes);if(parsed.HttpSeeds.Count>0)return Result<DownloadDraft>.Fail("unsupported-webseed","Этот .torrent содержит webseed-ссылки, которые пока не поддерживаются. Используйте magnet того же содержимого или .torrent без webseed.");ValidateTorrent(parsed);
                files=parsed.Files.Select((f,i)=>new DownloadFile(i.ToString(),f.Path,f.Length)).ToArray();total=files.Sum(f=>f.Bytes);
                preparation="cache";meta=Convert.ToHexString(SHA256.HashData(bytes))+".torrent";var path=DownloadPaths.Safe(profile.DirectoryPath,"downloads/metainfo/"+meta);Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if(!File.Exists(path))await File.WriteAllBytesAsync(path,bytes,cancellation);
                title=parsed.Name;
            }else{
                var r=descriptor!;
                total=r.Content.Headers.ContentLength??throw new InvalidDataException("Unknown size");validator=DownloadHttp.Validator(r);
                DownloadPaths.Safe(profile.DirectoryPath,title);files=[new("0",title,total)];
            }
            if(total<=0||total>2L*1024*1024*1024*1024||files.Length is 0 or >4096)throw new InvalidDataException("Download size quota");
            var draft=new DownloadDraft(Guid.NewGuid(),title,Array.AsReadOnly(files));await gate.WaitAsync(cancellation);try{
                foreach(var expired in drafts.Where(p=>p.Value.Expires<DateTimeOffset.UtcNow).Select(p=>p.Key).ToArray())drafts.Remove(expired);
                if(drafts.Count>=64)throw new InvalidDataException("Draft quota");drafts[draft.Id]=new(draft,address,meta,validator,total,DateTimeOffset.UtcNow.AddMinutes(5));
            }finally{gate.Release();}return Result<DownloadDraft>.Ok(draft);
        }catch(Exception e)when(e is not OutOfMemoryException){e.Data["download.preparation"]=preparation;TransferFailed?.Invoke(e);return Failure<DownloadDraft>(e,preparation);}
        finally{if(entered)preparing.Release();}
    }
    static void ValidateTorrent(Torrent torrent){
        if(torrent.Files.Count>4096||torrent.HttpSeeds.Count>0)throw new InvalidDataException("Unsupported torrent");
        var unique=new HashSet<string>(FileSystemPaths.Comparer);
        foreach(var file in torrent.Files){DownloadPaths.RelativeParts(file.Path);if(!unique.Add(file.Path.Replace('\\','/')))throw new InvalidDataException("Duplicate torrent path");}
        // Tracker HTTP requests are allowed only to public endpoints. No credentials.
        MagnetResolver.ValidateTrackers(torrent.AnnounceUrls.SelectMany(t=>t));
    }
    public ValueTask<Result<DownloadPlan>> PreviewAsync(DownloadSelection selection,CancellationToken ct)=>ValueTask.FromResult(Result<DownloadPlan>.Fail("unsupported","Сначала получите список файлов через PrepareAsync."));
    public async ValueTask<Result<DownloadPlan>> PlanAsync(Guid draft,IReadOnlyList<string> files,RootRef target,CancellationToken cancellation){
        await gate.WaitAsync(cancellation);try{
            if(!drafts.TryGetValue(draft,out var prepared)||prepared.Expires<DateTimeOffset.UtcNow)return Result<DownloadPlan>.Fail("stale-plan","Список файлов устарел. Получите его заново.");
            if(!state.Roots.TryGetValue(target.Id,out var root))return Result<DownloadPlan>.Fail("permission-denied","Выберите папку загрузки.");
            var selected=files.Distinct().Order().ToArray();
            if(selected.Length==0||selected.Any(id=>!prepared.Draft.Files.Any(f=>f.Id==id)))return Result<DownloadPlan>.Fail("invalid-input","Выберите хотя бы один настоящий файл.");
            var total=prepared.Draft.Files.Where(f=>selected.Contains(f.Id)).Sum(f=>f.Bytes);var blockers=new List<Fault>();
            try{if(!Directory.Exists(root))throw new DirectoryNotFoundException();if(DownloadPaths.Free(root)<total+64*1024*1024)blockers.Add(new("no-space","Недостаточно места в выбранной папке.",true));}catch(Exception e)when(e is IOException or UnauthorizedAccessException){blockers.Add(new("waiting-storage","Папка недоступна.",true));}
            var id=Guid.NewGuid();var digest=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new{draft,selected,target,id}))));var plan=new DownloadPlan(id,digest,DateTimeOffset.UtcNow.AddMinutes(5),total,blockers);
            foreach(var expired in plans.Where(p=>p.Value.Plan.Expires<DateTimeOffset.UtcNow).Select(p=>p.Key).ToArray())plans.Remove(expired);
            if(plans.Count>=64)return Result<DownloadPlan>.Fail("quota-exceeded","Слишком много планов.");plans[id]=new(plan,prepared,selected,target.Id);return Result<DownloadPlan>.Ok(plan);
        }finally{gate.Release();}
    }
    public ValueTask<Result<Job>> EnqueueAsync(Command command,Guid planId,string digest,CancellationToken cancellation)=>EnqueueCore(command,planId,digest,null,null,cancellation);
    async ValueTask<Result<Job>> EnqueueCore(Command command,Guid planId,string digest,PeerAccessLease? access,PeerCommandReceipt? receipt,CancellationToken cancellation){
        Planned? check;await gate.WaitAsync(cancellation);try{check=state.Receipts.ContainsKey(command.Id)?null:plans.GetValueOrDefault(planId);}finally{gate.Release();}
        if(check!=null){
            try{
                if(check.Prepared.Torrent==null){using var response=await http.SendAsync(new(check.Prepared.Address),HttpMethod.Head,0,null,cancellation);response.EnsureSuccessStatusCode();if(response.Content.Headers.ContentLength!=check.Prepared.Total||DownloadHttp.Validator(response)!=check.Prepared.Validator)return Result<Job>.Fail("stale-plan","Файл на сервере изменился. Получите список заново.");}
            }catch(Exception e)when(e is not OutOfMemoryException){return Failure<Job>(e);}
        }
        await gate.WaitAsync(cancellation);try{
            if(receipt!=null&&access!=null){var prior=LookupPeerReceipt(access,receipt.Command,receipt.Digest);if(prior!=null)return Result<Job>.Ok(prior.Result);if(state.PeerReceipts.Count>=1000)throw new SyncProtocolException("quota-exceeded");}
            if(state.Receipts.TryGetValue(command.Id,out var existing))return existing.Plan==planId&&existing.Digest==digest?Result<Job>.Ok(Snapshot(state.Jobs.Single(j=>j.Id==existing.Job))):Result<Job>.Fail("conflict","Идентификатор команды уже использован для другого плана.");
            if(!plans.TryGetValue(planId,out var p)||p.Plan.Digest!=digest||p.Plan.Expires<DateTimeOffset.UtcNow||p.Plan.Blockers.Count>0)return Result<Job>.Fail("stale-plan","План устарел или содержит препятствия. Проверьте выбор заново.");
            if(state.Jobs.Count>=100||state.Receipts.Count>=1000)return Result<Job>.Fail("quota-exceeded","Очередь достигла лимита100 заданий.");
            var root=state.Roots[p.Root];if(!Directory.Exists(root)||DownloadPaths.Free(root)<p.Plan.Bytes+64*1024*1024)return Result<Job>.Fail("no-space","Папка недоступна или недостаточно места.",true);
            var stored=new Stored(Guid.NewGuid(),p.Prepared.Draft.Title,p.Prepared.Address,p.Prepared.Torrent,p.Prepared.Validator,p.Plan.Bytes!.Value,p.Selected,p.Prepared.Draft.Files.ToArray(),p.Root);
            state.Jobs.Add(stored);state.Receipts[command.Id]=new(stored.Id,planId,digest);
            if(receipt!=null)state.PeerReceipts[PeerKey(receipt.Peer,receipt.Pin,receipt.Command)]=receipt with{Result=Snapshot(stored)};
            try{await profile.WriteDownloadsAsync(JsonSerializer.Serialize(state),access,cancellation);}catch{state.Jobs.Remove(stored);state.Receipts.Remove(command.Id);if(receipt!=null)state.PeerReceipts.Remove(PeerKey(receipt.Peer,receipt.Pin,receipt.Command));throw;}Changed?.Invoke();return Result<Job>.Ok(Snapshot(stored));
        }catch(Exception e)when(e is not OutOfMemoryException){return Failure<Job>(e);}finally{gate.Release();}
    }
    public async ValueTask<Result<IReadOnlyList<DownloadEntry>>> ListAsync(CancellationToken cancellation){await gate.WaitAsync(cancellation);try{return Result<IReadOnlyList<DownloadEntry>>.Ok(state.Jobs.Select(j=>new DownloadEntry(Snapshot(j),j.Title,Path.Combine(state.Roots[j.Root],"MediaHub-"+j.Id.ToString("N")),j.Files.Where(f=>j.Selected.Contains(f.Id)).ToArray())).ToArray());}finally{gate.Release();}}
    public async ValueTask<Result<DownloadLimits>> LimitsAsync(DownloadLimits? limits,CancellationToken cancellation){await gate.WaitAsync(cancellation);try{
        if(limits!=null){if(limits.Active is <1 or >4||limits.DownloadKiB is <0 or >1048576||limits.UploadKiB is <1 or >1048576)return Result<DownloadLimits>.Fail("invalid-input","Активных заданий1–4, скорости в КиБ/с;0 загрузки — без лимита.");state.Limits=limits;await SaveAsync();bandwidth.Set(limits.DownloadKiB,limits.UploadKiB);}return Result<DownloadLimits>.Ok(state.Limits);
    }finally{gate.Release();}}
    public ValueTask<Result<Job>> ControlAsync(Command command,Guid jobId,string action,CancellationToken cancellation)=>ControlCore(command,jobId,action,null,null,cancellation);
    async ValueTask<Result<Job>> ControlCore(Command command,Guid jobId,string action,PeerAccessLease? access,PeerCommandReceipt? receipt,CancellationToken cancellation){await gate.WaitAsync(cancellation);try{
        if(receipt!=null&&access!=null){var prior=LookupPeerReceipt(access,receipt.Command,receipt.Digest);if(prior!=null)return Result<Job>.Ok(prior.Result);if(state.PeerReceipts.Count>=1000)throw new SyncProtocolException("quota-exceeded");}
        int index=state.Jobs.FindIndex(j=>j.Id==jobId);if(index<0)return Result<Job>.Fail("not-found","Задание не найдено.");var j=state.Jobs[index];
        if(command.ExpectedVersion!=j.Revision.ToString())return Result<Job>.Fail("conflict","Состояние задания изменилось. Обновите очередь.",true);
        if(j.Status is JobState.Completed or JobState.Cancelled)return Result<Job>.Fail("conflict","Задание уже завершено.");
        JobState next=action switch{"pause"=>running.ContainsKey(j.Id)?JobState.Pausing:JobState.Paused,"resume" when !running.ContainsKey(j.Id)=>JobState.Queued,"cancel"=>running.ContainsKey(j.Id)?JobState.Cancelling:JobState.Cancelled,_=>j.Status};
        if(next==j.Status)return Result<Job>.Fail("invalid-input","Действие сейчас недоступно.");var before=j;j=j with{Status=next,Revision=j.Revision+1,Error=null};state.Jobs[index]=j;
        if(receipt!=null)state.PeerReceipts[PeerKey(receipt.Peer,receipt.Pin,receipt.Command)]=receipt with{Result=Snapshot(j)};
        try{await profile.WriteDownloadsAsync(JsonSerializer.Serialize(state),access,cancellation);}catch{state.Jobs[index]=before;if(receipt!=null)state.PeerReceipts.Remove(PeerKey(receipt.Peer,receipt.Pin,receipt.Command));throw;}
        if(running.TryGetValue(j.Id,out var cts))cts.Cancel();Changed?.Invoke();return Result<Job>.Ok(Snapshot(j));
    }finally{gate.Release();}}
    public async IAsyncEnumerable<Job> ObserveAsync([System.Runtime.CompilerServices.EnumeratorCancellation]CancellationToken cancellation){while(!cancellation.IsCancellationRequested){var list=await ListAsync(cancellation);foreach(var entry in list.Value!)yield return entry.Job;await Task.Delay(1000,cancellation);}}
    public async ValueTask DisposeAsync(){stopping.Cancel();await worker;http.Dispose();stopping.Dispose();}
}
