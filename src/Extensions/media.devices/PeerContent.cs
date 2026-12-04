using System.Text.Json;
using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace GeneratedExtension;

public sealed partial class Extension {
    string address="";DeviceDownloadDraft? draft;readonly HashSet<string> downloadFiles=[];
    sealed record Pending(Guid Peer,DeviceEnqueue Command);
    Pending? pending;bool pendingLoaded;
    sealed record PendingControl(Guid Peer,DeviceControl Command);
    PendingControl? pendingControl;
    static string Size(string? raw)=>long.TryParse(raw,out var bytes)?bytes<1024*1024?Math.Max(1,bytes/1024d).ToString("0.#")+" КБ":bytes<1024L*1024*1024?(bytes/1024d/1024).ToString("0.#")+" МБ":(bytes/1024d/1024/1024).ToString("0.##")+" ГБ":"Размер неизвестен";
    ViewNode FilesPage(IExtensionContext context){
        var c=Context(context);var peer=Peer(context);if(c==null||peer==null)return Column(Text("Устройство недоступно.","status"),Button("К устройствам",()=>context.Navigate(Home)));
        string root=context.Arguments.GetValueOrDefault("root")??"",cursor=context.Arguments.GetValueOrDefault("cursor")??"",key=peer.Id+":"+root+":"+cursor;
        if(loadedFiles!=key&&!busy){loadedFiles=key;files=null;Run(c,async ct=>{roots=Value(await c.Peers!.RootsAsync(peer.Id,ct));if(root.Length>0)files=Value(await c.Peers.FilesAsync(peer.Id,root,cursor.Length==0?null:cursor,ct));});}
        var items=new List<ViewNode>{Button("К устройству",()=>c.Navigate(Detail,new Dictionary<string,string>{{"peer",peer.Id.ToString()}}),"flat"),Text(root.Length==0?"Файлы «"+peer.Name+"»":roots.FirstOrDefault(r=>r.Id==root)?.Name??"Файлы","h1"),Feedback()};
        if(root.Length==0){
            if(!busy&&roots.Length==0)items.Add(Text("Владелец устройства пока не открыл доступ к папкам. Измените права на этом устройстве.","muted"));
            foreach(var entry in roots){var r=entry;items.Add(Button(r.Name,()=>c.Navigate(Files,new Dictionary<string,string>{{"peer",peer.Id.ToString()},{"root",r.Id}}),enabled:!busy));}
        }else{
            items.Add(Button("Все папки устройства",()=>c.Navigate(Files,new Dictionary<string,string>{{"peer",peer.Id.ToString()}}),"flat"));
            if(files is {} page){
                if(page.Files.Length==0)items.Add(Text("В этой папке пока нет доступных файлов.","muted"));
                foreach(var asset in page.Files){var f=asset;var actions=new List<ViewNode>();if(f.Document==Guid.Empty)actions.Add(Button("Смотреть",()=>c.PlayRemote(peer.Id,f),"primary",!busy));
                    actions.Add(Button("Сохранить",()=>Run(c,async ct=>{long next=0;var copied=Value(await c.Peers!.CopyAsync(peer.Id,f,(received,total)=>{long now=Environment.TickCount64;if(now<next&&received<total)return;next=now+250;c.Post(()=>{copyReceived=received;copyTotal=total;c.Refresh();});},ct));c.Post(()=>c.ShowDialog("Копия сохранена",Column(Text(f.Name,"title"),Text("Файл проверен и доступен без сети.","status"),Button("Открыть",()=>{c.CloseDialog();c.Navigate(copied.Kind=="documents"?"media.documents:reader.page":"media.video:playback.player",new Dictionary<string,string>{{"id",copied.Item.ToString()},{"local","true"}});},"primary"),Button("Закрыть",c.CloseDialog))));}),enabled:!busy));
                    items.Add(Frame(Text(f.Name,"title"),Text(f.Format.ToUpperInvariant()+" · "+Size(f.Bytes)+(f.Document!=Guid.Empty?" · версия "+f.Revision.ToString("N")[..8]:""),"caption"),Row(actions.ToArray())));
                }
                if(page.Cursor!=null)items.Add(Button("Следующая страница",()=>c.Navigate(Files,new Dictionary<string,string>{{"peer",peer.Id.ToString()},{"root",root},{"cursor",page.Cursor}}),enabled:!busy));
            }
        }
        items.Add(Button("Обновить список",()=>{loadedFiles="";c.Refresh();},"flat",!busy));return Clean(Column(items.ToArray()));
    }
    ViewNode JobsPage(IExtensionContext context){
        var c=Context(context);var peer=Peer(context);if(c==null||peer==null)return Text("Устройство недоступно.","status");
        if(loadedJobs!=peer.Id.ToString()&&!busy){loadedJobs=peer.Id.ToString();Run(c,async ct=>{if(!pendingLoaded){var raw=await c.Scope.State.ReadAsync("remote-pending",ct);pending=raw==null?null:JsonSerializer.Deserialize<Pending>(raw);raw=await c.Scope.State.ReadAsync("remote-control-pending",ct);pendingControl=raw==null?null:JsonSerializer.Deserialize<PendingControl>(raw);pendingLoaded=true;}if(peer.Received.DownloadRead)jobs=Value(await c.Peers!.JobsAsync(peer.Id,ct));else jobs=[];});}
        var items=new List<ViewNode>{Button("К устройству",()=>c.Navigate(Detail,new Dictionary<string,string>{{"peer",peer.Id.ToString()}}),"flat"),Text("Загрузки «"+peer.Name+"»","h1"),Feedback()};
        if(pendingControl is {} control)items.Add(Button("Проверить команду управления",()=>CheckControl(c,control),"primary",!busy));
        if(pending is {} waiting){items.Add(Text("Результат отправки ещё не подтверждён. Сначала проверьте его, чтобы не создать повторное задание.","status"));items.Add(Button("Проверить отправку",()=>CheckPending(c,waiting),"primary",!busy));}
        else{
            items.Add(Input("Ссылка на файл, торрент или magnet",address,v=>address=v));
            items.Add(Button("Выбрать файлы",()=>Run(c,async ct=>{draft=Value(await c.Peers!.PrepareAsync(peer.Id,address,ct));downloadFiles.Clear();foreach(var file in draft.Files)downloadFiles.Add(file.Id);},()=>DownloadSelection(c,peer.Id)),"primary",!busy));
        }
        if(!busy&&jobs.Length==0)items.Add(Text(peer.Received.DownloadRead?"Очередь пуста.":"Просмотр очереди не разрешён владельцем устройства.","muted"));
        foreach(var entry in jobs){var j=entry;var actions=new List<ViewNode>();
            if(j.State is "Queued" or "Resolving" or "Downloading" or "WaitingNetwork" or "WaitingStorage")actions.Add(Button("Пауза",()=>Control(c,peer.Id,j,"pause"),enabled:!busy));
            if(j.State is "Paused" or "Failed")actions.Add(Button("Продолжить",()=>Control(c,peer.Id,j,"resume"),enabled:!busy));
            if(j.State is not ("Completed" or "Cancelled"))actions.Add(Button("Отменить",()=>Control(c,peer.Id,j,"cancel"),"flat",!busy));
            items.Add(Frame(Text(j.Title.Length==0?"Загрузка":j.Title,"title"),Text(JobLabel(j.State)+" · "+Size(j.Received)+" / "+Size(j.Total),"status"),Row(actions.ToArray())));
        }
        items.Add(Button("Обновить очередь",()=>{loadedJobs="";c.Refresh();},"flat",!busy));return Clean(Column(items.ToArray()));
    }
    static string JobLabel(string state)=>state switch{"Queued"=>"В очереди","Resolving"=>"Получаем список файлов","Downloading"=>"Загружается","Finalizing"=>"Проверяем файл","Completed"=>"Готово","Pausing"=>"Приостанавливается","Paused"=>"На паузе","WaitingNetwork"=>"Ожидает сеть","WaitingStorage"=>"Ожидает хранилище","Failed"=>"Не удалось загрузить","Cancelling"=>"Отменяется","Cancelled"=>"Отменено",_=>"Обновляем состояние"};
    void Control(IPeerContext c,Guid peer,DeviceJob job,string action){
        if(pendingControl!=null){error="Сначала проверьте результат предыдущей команды.";c.Refresh();return;}
        Run(c,async ct=>{pendingControl=new(peer,new(Guid.NewGuid(),job.Id,job.Version,action));await c.Scope.State.WriteAsync("remote-control-pending",JsonSerializer.Serialize(pendingControl),ct);await SubmitControl(c,pendingControl,ct);});
    }
    async Task SubmitControl(IPeerContext c,PendingControl waiting,CancellationToken ct){
        var receipt=await c.Peers!.ReceiptAsync(waiting.Peer,waiting.Command.Command,ct);
        if(!receipt.Success){if(receipt.Error!.Code!="not-found")Value(receipt);Value(await c.Peers.ControlAsync(waiting.Peer,waiting.Command,ct));}
        pendingControl=null;await c.Scope.State.WriteAsync("remote-control-pending","null",ct);loadedJobs="";
    }
    void CheckControl(IPeerContext c,PendingControl waiting)=>Run(c,ct=>SubmitControl(c,waiting,ct));
    void DownloadSelection(IPeerContext c,Guid peer){
        if(draft==null)return;var d=draft;
        var rows=d.Files.Select(f=>Check(f.Name+" · "+Size(f.Bytes),downloadFiles.Contains(f.Id),v=>{if(v)downloadFiles.Add(f.Id);else downloadFiles.Remove(f.Id);})).ToArray();
        c.ShowDialog("Выберите файлы",Column(Text(d.Title,"title"),Column(rows),Text("Файлы будут загружены в медиакаталог выбранного устройства.","muted"),
            Button("Скачать выбранное",()=>{c.CloseDialog();Run(c,async ct=>{
                var plan=Value(await c.Peers!.PlanAsync(peer,d.Draft,downloadFiles.ToArray(),ct));if(plan.Blockers.Length>0)throw new UiFailure(new("blocked-plan","План содержит препятствия. Обновите список файлов и проверьте свободное место.",true));
                pending=new(peer,new(Guid.NewGuid(),plan.Plan,plan.Digest));await c.Scope.State.WriteAsync("remote-pending",JsonSerializer.Serialize(pending),ct);
                var sent=await c.Peers.EnqueueAsync(peer,pending.Command,ct);
                if(!sent.Success){var receipt=await c.Peers.ReceiptAsync(peer,pending.Command.Command,ct);if(!receipt.Success)Value(sent);}
                pending=null;await c.Scope.State.WriteAsync("remote-pending","null",ct);address="";draft=null;jobs=Value(await c.Peers.JobsAsync(peer,ct));
            });},"primary"),Button("Отмена",c.CloseDialog)));
    }
    void CheckPending(IPeerContext c,Pending waiting)=>Run(c,async ct=>{
        var receipt=await c.Peers!.ReceiptAsync(waiting.Peer,waiting.Command.Command,ct);
        if(!receipt.Success){
            // Retry exactly the original intent only after a definite not-found;
            // a timeout/offline response must never allocate a new command UUID.
            if(receipt.Error!.Code!="not-found")Value(receipt);
            var retried=await c.Peers.EnqueueAsync(waiting.Peer,waiting.Command,ct);
            if(!retried.Success&&retried.Error!.Code=="stale-plan"){
                // A definite missing receipt and expired original plan cannot have
                // committed this command. Clear only this rejected intent.
                pending=null;await c.Scope.State.WriteAsync("remote-pending","null",ct);
                throw new UiFailure(new("stale-plan","Отправка не выполнена: план устарел. Выберите файлы заново.",true));
            }
            Value(retried);
        }
        pending=null;await c.Scope.State.WriteAsync("remote-pending","null",ct);jobs=Value(await c.Peers.JobsAsync(waiting.Peer,ct));
    });
    ViewNode ConflictsPage(IExtensionContext context){
        var c=Context(context);if(c==null)return Text("Связь устройств недоступна.");
        var items=new List<ViewNode>{Button("К устройствам",()=>c.Navigate(Home),"flat"),Text("Изменения устройств","h1"),Feedback()};
        if(conflicts.Length==0)items.Add(Text("Нет изменений, требующих выбора.","status"));
        foreach(var conflict in conflicts){var d=conflict;var options=new List<ViewNode>{Text(d.Dataset switch{"progress"=>"Позиция просмотра","settings"=>"Оформление","sources"=>"Сохранённая ссылка",_=>"Документ"},"section"),Text("Выберите значение. Остальные версии останутся в истории.","muted")};
            foreach(var option in d.Options){var o=option;options.Add(Button(o.Summary+(o.Current?" · сейчас используется":""),()=>c.ShowDialog("Использовать это значение?",Column(Text(o.Summary),Button("Использовать",()=>{c.CloseDialog();Run(c,async ct=>{Value(await c.Peers!.ResolveAsync(d,o.Id,ct));conflicts=Value(await c.Peers.ConflictsAsync(ct));});},"primary"),Button("Отмена",c.CloseDialog))),enabled:!busy));}
            items.Add(Frame(options.ToArray()));
        }
        items.Add(Button("Обновить изменения",()=>Run(c,async ct=>conflicts=Value(await c.Peers!.ConflictsAsync(ct))),"flat",!busy));return Clean(Column(items.ToArray()));
    }
}
