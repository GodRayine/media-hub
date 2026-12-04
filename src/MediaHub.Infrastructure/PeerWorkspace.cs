using System.Text;
using System.Text.Json;
using MediaHub.Application.Contracts;
namespace MediaHub.Infrastructure;

public sealed class PeerWorkspace(SqliteProfile profile,Func<CancellationToken,Task<IPeerIdentity>> openIdentity,string name,PeerHostServices services,Func<bool>? automaticAllowed=null) : IPeerWorkspace,IAsyncDisposable {
    readonly SemaphoreSlim opening=new(1,1);
    readonly CancellationTokenSource lifetime=new();
    IPeerIdentity? identity;PeerNode? node;string status="Подключите устройства к одной домашней сети.";
    public event Action? Changed;
    public PeerNode? Node=>node;
    public void SetAutomatic(bool active)=>node?.SetAutomatic(active);
    async Task<PeerNode> Ready(CancellationToken ct){
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct,lifetime.Token);ct=stop.Token;
        await opening.WaitAsync(ct);try{
            if(node!=null)return node;
            identity??=await openIdentity(ct);await profile.ConfigureSyncAsync(identity.DeviceId,ct:ct);
            var address=PeerNode.LanAddress()??throw new SyncProtocolException("lan-unavailable");
            try{node=await PeerNode.OpenAsync(profile,identity,name,address,services,ct,automatic:automaticAllowed?.Invoke()??true);}catch{identity.Dispose();identity=null;throw;}
            node.SetAutomatic(automaticAllowed?.Invoke()??true);node.Changed+=()=>Changed?.Invoke();status=node.DiscoveryNotice??node.State.StorageNotice??"";return node;
        }finally{opening.Release();}
    }
    static PeerGrants Grants(DevicePermissions p)=>new(p.ReadDatasets.ToArray(),p.WriteDatasets.ToArray(),p.BrowseRoots.ToArray(),p.ReadRoots.ToArray(),p.DownloadRead,p.DownloadControl);
    static DevicePermissions Grants(PeerGrants p)=>new(p.ReadDatasets.ToArray(),p.WriteDatasets.ToArray(),p.BrowseRoots.ToArray(),p.ReadRoots.ToArray(),p.DownloadRead,p.DownloadControl);
    static DeviceRoot Root(PeerRoot r)=>new(r.Id,r.Name,r.Kind);
    static PeerFile File(DeviceFile f)=>new(f.Root,f.Sha256,f.Bytes,f.Name,f.Format,f.Document,f.Revision);
    static DeviceFile File(PeerFile f)=>new(f.Root,f.Sha256,f.Bytes,f.Name,f.Format,f.Document,f.Revision);
    static DeviceJob Job(PeerJob j)=>new(j.Id,j.Version,j.State,j.Received,j.Total,j.Title,j.Error);
    static DeviceReceipt Receipt(PeerReceipt r)=>new(r.Command,r.Kind,r.Digest,Job(r.Job),r.Completed);
    static Fault Fault(Exception e){
        string code=e switch{SyncProtocolException p=>p.Code,PeerIdentityUnavailableException p=>p.Code,OperationCanceledException=>"cancelled",_=>"peer-offline"};
        string message=code switch{
            "lan-unavailable"=>"Домашняя сеть недоступна. Подключитесь к Wi-Fi или кабельной сети и повторите попытку.",
            "grant-denied" or "unauthenticated" or "peer-not-trusted"=>"Нет разрешения на это действие. Проверьте права на другом устройстве.",
            "awaiting-local-confirmation" or "awaiting-remote-confirmation"=>"Сначала подтвердите права на другом устройстве, затем обновите этот экран.",
            "pair-window-expired" or "pair-claim-expired" or "expired-or-invalid-invitation"=>"Срок приглашения истёк. Создайте новое приглашение на другом устройстве.",
            "invalid-invitation"=>"Проверьте приглашение. Нужна полная строка, начинающаяся с mhpair1:.",
            "stale-plan" or "conflict" or "sync-conflict-changed"=>"Данные изменились. Обновите список и подтвердите выбор заново.",
            "waiting-storage" or "asset-quota"=>"Не хватает места или хранилище недоступно. Освободите место и повторите попытку.",
            "asset-hash-mismatch" or "asset-changed-or-unavailable" or "asset-changed"=>"Файл изменился или недоступен. Обновите список файлов на другом устройстве.",
            "cancelled"=>"Действие отменено. Незавершённое копирование можно продолжить повторным запуском.",
            "document-metadata-required"=>"Сначала синхронизируйте документы, затем получите файл версии.",
            "quota-exceeded" or "snapshot-quota"=>"Достигнут предел хранения или одновременных операций. Дождитесь завершения передачи и повторите попытку.",
            _ when code.StartsWith("identity-",StringComparison.Ordinal)||code.Contains("secret-service",StringComparison.Ordinal)=>OperatingSystem.IsAndroid()?"Не удалось открыть защищённый ключ устройства. Повторите подключение. Локальная библиотека доступна.":"Защищённое хранилище ключей недоступно. Разблокируйте системную связку ключей и повторите попытку. Локальная библиотека доступна.",
            _=>"Устройство недоступно. Проверьте домашнюю сеть, адрес устройства и разрешение приложения в сетевом экране. Затем повторите попытку."
        };return new(code,message,true);
    }
    async ValueTask<Result<T>> Run<T>(Func<PeerNode,CancellationToken,Task<T>> action,CancellationToken ct){
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct,lifetime.Token);
        try{return Result<T>.Ok(await action(await Ready(stop.Token),stop.Token));}catch(Exception e)when(e is not OutOfMemoryException){return new(default,Fault(e));}
    }
    ValueTask<Result<bool>> Change(Func<PeerNode,CancellationToken,Task> action,CancellationToken ct)=>Run(async(n,c)=>{await action(n,c);return true;},ct);
    public async ValueTask<Result<DeviceWorkspaceState>> ReadAsync(CancellationToken ct){
        try{
            var n=await Ready(ct);var exchanges=n.ExchangeStates.ToDictionary(p=>p.Peer);
            var peers=(await n.ReadAsync(ct)).Select(p=>{exchanges.TryGetValue(p.DeviceId,out var s);return new DeviceEntry(p.DeviceId,p.Name,p.Endpoint,p.SpkiSha256,p.State,Grants(p.GrantedToPeer),Grants(p.GrantedByPeer),p.LocalConfirmed,p.RemoteConfirmed,p.Audit?.Client??false,p.ExpiresUtc,s?.Status??"unknown",s?.LastSuccess);}).ToArray();
            return Result<DeviceWorkspaceState>.Ok(new(true,status,n.State.Endpoint,n.State.Persistent,(await n.OwnRootsAsync(ct)).Select(Root).ToArray(),peers,n.Nearby.Select(p=>new DeviceNearby(p.Name,p.Endpoint)).ToArray()));
        }catch(OperationCanceledException e){return new(default,Fault(e));}
        catch(Exception e)when(e is not OutOfMemoryException){var fault=Fault(e);status=fault.Message;await profile.RecordAsync("peers.open-failed."+fault.Code,e);return Result<DeviceWorkspaceState>.Ok(new(false,status,"",identity?.Persistent??false,[],[],[]));}
    }
    public ValueTask<Result<DeviceInvitation>> InviteAsync(CancellationToken ct)=>Run(async(n,c)=>{var i=await n.InviteAsync(c);return new DeviceInvitation(i.Encode(),i.ExpiresUtc);},ct);
    public ValueTask<Result<bool>> CancelInvitationAsync(CancellationToken ct)=>Change((n,c)=>n.Pairing.CancelAsync(c),ct);
    public ValueTask<Result<Guid>> ClaimAsync(string invitation,DevicePermissions offered,CancellationToken ct)=>Run(async(n,c)=>(await n.ClaimAsync(invitation,Grants(offered),c)).DeviceId,ct);
    public ValueTask<Result<bool>> RefreshClaimAsync(Guid id,CancellationToken ct)=>Change(async(n,c)=>{await n.RefreshClaimAsync(id,c);},ct);
    public ValueTask<Result<bool>> ConfirmAsync(Guid id,DevicePermissions offered,DevicePermissions accepted,CancellationToken ct)=>Change(async(n,c)=>{await n.ConfirmAsync(id,Grants(offered),Grants(accepted),c);},ct);
    public ValueTask<Result<bool>> PermissionsAsync(Guid id,DevicePermissions p,CancellationToken ct)=>Change((n,c)=>n.SetGrantsAsync(id,Grants(p),c),ct);
    public ValueTask<Result<bool>> RevokeAsync(Guid id,CancellationToken ct)=>Change((n,c)=>n.RevokeAsync(id,c),ct);
    public ValueTask<Result<bool>> ExchangeAsync(Guid id,CancellationToken ct)=>Change((n,c)=>n.ExchangeAsync(id,c),ct);
    public ValueTask<Result<bool>> EndpointAsync(Guid id,string endpoint,CancellationToken ct)=>Change((n,c)=>n.SetEndpointAsync(id,endpoint,c),ct);
    public ValueTask<Result<DeviceRoot[]>> RootsAsync(Guid id,CancellationToken ct)=>Run(async(n,c)=>(await n.RemoteRootsAsync(id,c)).Select(Root).ToArray(),ct);
    public ValueTask<Result<DeviceFilePage>> FilesAsync(Guid id,string root,string? cursor,CancellationToken ct)=>Run(async(n,c)=>{var page=await n.RemoteFilesAsync(id,root,cursor,c);return new DeviceFilePage(page.Files.Select(File).ToArray(),page.Cursor);},ct);
    public ValueTask<Result<DeviceCopy>> CopyAsync(Guid id,DeviceFile file,Action<long,long>? progress,CancellationToken ct)=>Run(async(n,c)=>{var r=await n.CopyAsync(id,File(file),progress,c);return new DeviceCopy(r.Kind,r.Item);},ct);
    public ValueTask<Result<DeviceJob[]>> JobsAsync(Guid id,CancellationToken ct)=>Run(async(n,c)=>(await n.RemoteJobsAsync(id,c)).Select(Job).ToArray(),ct);
    public ValueTask<Result<DeviceDownloadDraft>> PrepareAsync(Guid id,string address,CancellationToken ct)=>Run(async(n,c)=>{var d=await n.PrepareRemoteAsync(id,address,c);return new DeviceDownloadDraft(d.Draft,d.Title,d.Files.Select(f=>new DeviceDownloadFile(f.Id,f.Name,f.Bytes)).ToArray());},ct);
    public ValueTask<Result<DeviceDownloadPlan>> PlanAsync(Guid id,Guid draft,string[] selected,CancellationToken ct)=>Run(async(n,c)=>{var p=await n.PlanRemoteAsync(id,draft,selected,c);return new DeviceDownloadPlan(p.Plan,p.Digest,p.Expires,p.Bytes,p.Blockers);},ct);
    public ValueTask<Result<DeviceReceipt>> EnqueueAsync(Guid id,DeviceEnqueue cmd,CancellationToken ct)=>Run(async(n,c)=>Receipt(await n.EnqueueRemoteAsync(id,new(cmd.Command,cmd.Plan,cmd.Digest),c)),ct);
    public ValueTask<Result<DeviceReceipt>> ControlAsync(Guid id,DeviceControl cmd,CancellationToken ct)=>Run(async(n,c)=>Receipt(await n.ControlRemoteAsync(id,new(cmd.Command,cmd.Job,cmd.ExpectedVersion,cmd.Action),c)),ct);
    public ValueTask<Result<DeviceReceipt>> ReceiptAsync(Guid id,Guid cmd,CancellationToken ct)=>Run(async(n,c)=>Receipt(await n.RemoteReceiptAsync(id,cmd,c)),ct);
    public ValueTask<Result<DeviceConflict[]>> ConflictsAsync(CancellationToken ct)=>Run(async(_,c)=>{
        var result=new List<DeviceConflict>();foreach(var dataset in SyncWire.Datasets)foreach(var reg in await profile.ReadSyncRegistersAsync(dataset,c))if(reg.Heads.Length>1)result.Add(new(dataset,reg.Kind,reg.EntityId,SqliteProfile.ConflictVersion(reg.Heads),reg.Heads.Select(o=>new DeviceConflictOption(o.Id,Summary(o),o.Id==reg.Preferred)).ToArray()));return result.ToArray();
    },ct);
    static string Summary(SyncOperation op)=>op.Actor.Dataset switch{
        "settings"=>op.Payload.GetString() switch{"dark"=>"Тёмная тема","light"=>"Светлая тема",_=>"Системная тема"},
        "progress"=>op.Payload.GetProperty("Completed").GetBoolean()?"Просмотрено":"Позиция "+(SyncWire.Counter(op.Payload.GetProperty("PositionMs").GetString()!,true)/1000)+" сек.",
        "sources"=>op.Payload.GetProperty("Name").GetString()+(op.Payload.GetProperty("Deleted").GetBoolean()?" · удалён":" · сохранён"),
        _=>op.EntityKind switch{"reading"=>"Позиция чтения","bookmark"=>"Закладка","preferred"=>"Предпочитаемая версия",_=>"Версия документа"}+" · "+op.CreatedUtc.ToLocalTime().ToString("dd.MM HH:mm")
    };
    public ValueTask<Result<bool>> ResolveAsync(DeviceConflict conflict,Guid choice,CancellationToken ct)=>Change(async(_,c)=>{await profile.ResolveSyncConflictAsync(conflict.Dataset,conflict.Kind,conflict.Entity,conflict.Version,choice,c);},ct);
    public async Task PublishThemeAsync(bool dark,CancellationToken ct=default){
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct,lifetime.Token);ct=stop.Token;
        await opening.WaitAsync(ct);try{identity??=await openIdentity(ct);await profile.ConfigureSyncAsync(identity.DeviceId,ct:ct);}finally{opening.Release();}
        await profile.PublishSyncAsync("settings","theme","app",JsonSerializer.SerializeToElement(dark?"dark":"light"),ct);Changed?.Invoke();
    }
    public async Task<string?> ThemeAsync(CancellationToken ct=default){var json=await profile.ReadAsync("sync.portable","theme",ct);return json==null?null:JsonSerializer.Deserialize<string>(json);}
    public async ValueTask DisposeAsync(){lifetime.Cancel();await opening.WaitAsync();try{if(node!=null)await node.DisposeAsync();else identity?.Dispose();}finally{opening.Release();lifetime.Dispose();}}
}

public sealed partial class SqliteProfile {
    internal static string ConflictVersion(IEnumerable<SyncOperation> heads)=>SyncWire.Hash(Encoding.UTF8.GetBytes(string.Join(',',heads.Select(o=>o.Id).Order())));
    internal Task ResolveSyncConflictAsync(string dataset,string kind,string entity,string version,Guid choice,CancellationToken ct)=>Submit(()=>{
        if(!SyncWire.Datasets.Contains(dataset))throw new SyncProtocolException("invalid-dataset");using var tx=db.BeginTransaction();var register=ReadRegister(dataset,kind+":"+entity,tx);var heads=register.Heads.Select(id=>Operation(id,tx)??throw new SyncProtocolException("not-found")).ToArray();
        if(ConflictVersion(heads)!=version)throw new SyncProtocolException("sync-conflict-changed");var selected=heads.SingleOrDefault(o=>o.Id==choice)??throw new SyncProtocolException("sync-conflict-changed");
        Publish(tx,dataset,kind,entity,selected.Payload);ct.ThrowIfCancellationRequested();tx.Commit();return true;
    },ct);
}
