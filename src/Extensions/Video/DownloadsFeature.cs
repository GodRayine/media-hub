using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Video;
internal sealed class DownloadsFeature {
    const string Home="media.video:downloads.home",Plan="media.video:downloads.plan",Section="media.video:section";
    IReadOnlyList<DownloadEntry> jobs=[];DownloadDraft? draft;DownloadPlan? plan;RootInfo? target;Fault? error;
    readonly HashSet<string> selected=[];string address="",key="",active="1",down="0",up="128",editActive="",editDown="",editUp="",notice="";long generation=-1,serial;int filePage;bool busy,limitsOpen;CancellationTokenSource? operation;
    public void Register(IExtensionRegistrar r){
        r.AddNavigation(new("media.video:downloads.nav",Section,Home,"Загрузки",25));
        r.AddPage(new(Home,Section,"Загрузки",Queue));r.AddPage(new("media.video:downloads.add",Section,"Добавить загрузку",c=>{Bind(c);return Column(Input("Ссылка на файл, торрент или magnet",address,v=>address=v),Button("Далее",()=>OpenSelection(c),"primary",!busy),Feedback(c)).WithoutEmptyGroups();}){Layout=PageLayout.Dialog});r.AddPage(new(Plan,Section,"Выбор файлов",Selection){Layout=PageLayout.Dialog});
        r.AddAction(new("media.video:downloads.plan-action","video.download.plan","Выбрать загрузку",(c,a)=>c.Navigate(Plan,a),Style:"primary"));
    }
    void Cancel(){try{operation?.Cancel();}catch(ObjectDisposedException){}}
    void Bind(IExtensionContext c){
        if(c is not IDownloadExtensionContext bridge||generation==bridge.Scope.Generation||bridge.Downloads==null)return;
        generation=bridge.Scope.Generation;serial++;Cancel();busy=false;draft=null;plan=null;target=null;jobs=[];error=null;key="";
        if(bridge.Downloads is not {} service)return;
        _=bridge.Scope.RunAsync(async ct=>{
            if(bridge is IMediaDirectoryContext media&&media.MediaDirectory is {} directory){var root=await directory.DownloadTargetAsync(null,ct);bridge.Post(()=>{if(target==null){target=root.Value;if(!root.Success)error=root.Error;if(bridge.CurrentPage is Home or Plan)c.Refresh();}});}
            var limits=await service.LimitsAsync(null,ct);if(limits.Success)bridge.Post(()=>{active=limits.Value!.Active.ToString();down=limits.Value.DownloadKiB.ToString();up=limits.Value.UploadKiB.ToString();});
            while(!ct.IsCancellationRequested){var result=await service.ListAsync(ct);bridge.Post(()=>{if(result.Success){var changed=jobs.Count!=result.Value!.Count||!jobs.Select(j=>j.Job).SequenceEqual(result.Value.Select(j=>j.Job));jobs=result.Value;if(changed&&bridge.CurrentPage==Home)c.Refresh();}});await Task.Delay(1000,ct);}
        });
    }
    ViewNode Feedback(IExtensionContext c)=>busy?Frame(Text("Подготавливаем загрузку…","status"),Button("Отменить действие",()=>operation?.Cancel())):error!=null?Text(error.Message,error.Code=="cancelled"?"muted":"error"):notice.Length>0?Text(notice,"status"):Column();
    void Run<T>(IExtensionContext c,Func<IDownloadExtensionContext,CancellationToken,ValueTask<Result<T>>> work,Action<T> apply){
        if(c is not IDownloadExtensionContext bridge||bridge.Downloads==null){error=new("unsupported","Профиль загрузок недоступен.",true);c.Refresh();return;}
        Cancel();operation=CancellationTokenSource.CreateLinkedTokenSource(bridge.Scope.Stopping);var own=operation;long request=++serial;busy=true;error=null;notice="";c.Refresh();
        var pending=work(bridge,own.Token);_=Complete();
        async Task Complete(){Result<T> result;try{result=await pending;}catch(OperationCanceledException){result=Result<T>.Fail("cancelled","Действие отменено.");}catch(Exception e)when(e is not OutOfMemoryException){result=Result<T>.Fail("internal","Не удалось выполнить действие. Повторите попытку.",true);}
            own.Dispose();bridge.Post(()=>{if(serial!=request)return;busy=false;operation=null;if(result.Success)apply(result.Value!);else error=result.Error;c.Refresh();});}
    }
    void Prepare(IExtensionContext c,DownloadRequest request){draft=null;plan=null;selected.Clear();Run(c,(b,ct)=>b.Downloads!.PrepareAsync(request,ct),value=>{draft=value;filePage=0;foreach(var f in value.Files)selected.Add(f.Id);});}
    void OpenSelection(IExtensionContext c){if(busy)return;if(string.IsNullOrWhiteSpace(address)){error=new("invalid-input","Вставьте ссылку на файл, торрент или magnet.",false,"address");c.Refresh();return;}error=null;notice="";c.Refresh();key="direct";c.Navigate(Plan);Prepare(c,new(Address:address.Trim()));}
    ViewNode Queue(IExtensionContext c){
        Bind(c);var rows=new List<ViewNode>{Row(Text("Загрузки","h1"),Button("Настройки загрузок",()=>{limitsOpen=!limitsOpen;if(limitsOpen){editActive=active;editDown=down;editUp=up;}error=null;notice="";c.Refresh();},"flat",!busy) with{Icon="settings"}),
            Input("Ссылка на файл, торрент или magnet",address,v=>address=v),Button("Далее",()=>OpenSelection(c),"primary",!busy),Feedback(c)};
        if(limitsOpen)rows.Add(Limits(c));
        if(jobs.Count==0)rows.Add(Text("Загрузок пока нет. Вставьте ссылку, чтобы добавить видео.","supporting"));
        foreach(var entry in jobs){var j=entry.Job;var actions=new List<ViewNode>();
            if(j.State is JobState.Queued or JobState.Downloading or JobState.Resolving)actions.Add(Button("Пауза",()=>Control(c,j,"pause"),enabled:!busy));
            if(j.State is JobState.Paused or JobState.Failed or JobState.WaitingNetwork or JobState.WaitingStorage)actions.Add(Button("Продолжить",()=>Control(c,j,"resume"),enabled:!busy));
            if(j.State is not (JobState.Completed or JobState.Cancelled or JobState.Cancelling))actions.Add(Button("Отменить загрузку",()=>Control(c,j,"cancel"),enabled:!busy));
            rows.Add(Frame(Text(entry.Title,"title"),Text(StateName(j.State),"status"),Progress(j.Total>0?100d*j.Received/j.Total.Value:0,Size(j.Received)+" / "+Size(j.Total??0)),Text(entry.Destination,"small"),j.Error!=null?Text(j.Error.Message,"error"):Column(),Row(actions.ToArray())));
        }
        return Column(rows.ToArray()).WithoutEmptyGroups();
    }
    ViewNode Limits(IExtensionContext c)=>Frame(Text("Настройки загрузок","section"),Text("Меняются сразу для всей очереди. 0 — без ограничения скорости.","supporting"),
        Input("Одновременно загрузок (1–4)",editActive,v=>editActive=v) with{Enabled=!busy},Input("Загрузка, КиБ/с",editDown,v=>editDown=v) with{Enabled=!busy},Input("Отдача, КиБ/с",editUp,v=>editUp=v) with{Enabled=!busy},
        Row(Button("Сохранить",()=>{if(!int.TryParse(editActive,out var a)||a is <1 or >4||!int.TryParse(editDown,out var d)||d<0||!int.TryParse(editUp,out var u)||u<0){error=new("invalid-input","Укажите от 1 до 4 загрузок и неотрицательные целые скорости.",false);c.Refresh();return;}Run(c,(b,ct)=>b.Downloads!.LimitsAsync(new(a,d,u),ct),value=>{active=value.Active.ToString();down=value.DownloadKiB.ToString();up=value.UploadKiB.ToString();limitsOpen=false;notice="Настройки загрузок сохранены.";});},"primary",!busy),Button("Отмена",()=>{limitsOpen=false;error=null;c.Refresh();},enabled:!busy)));
    void Control(IExtensionContext c,Job job,string action)=>Run(c,(b,ct)=>b.Downloads!.ControlAsync(new(Guid.NewGuid(),job.Version),job.Id,action,ct),_=>{});
    ViewNode Selection(IExtensionContext c){
        Bind(c);var args=c.Arguments;var incoming=args.TryGetValue("address",out var candidate)?candidate:args.GetValueOrDefault("releaseId","")+"/"+args.GetValueOrDefault("optionId","");
        if(incoming!="/"&&key!=incoming){key=incoming;draft=null;plan=null;selected.Clear();}
        var rows=new List<ViewNode>{Feedback(c)};
        if(draft==null){rows.Add(Text("Сначала получите настоящий список файлов. Это не запускает скачивание.","muted"));
            if(args.TryGetValue("address",out var url))rows.Add(Button("Получить файлы",()=>Prepare(c,new(Address:url)),"primary",!busy));
            else rows.Add(Button("Изменить ссылку",()=>c.Navigate("media.video:downloads.add")));
        }else{
            rows.Add(Text(draft.Title,"title"));rows.Add(Text("Выбрано: "+selected.Count+" из "+draft.Files.Count,"label"));
            if(draft.Files.Count>1){rows.Add(Row(Button("Все",()=>{foreach(var f in draft.Files)selected.Add(f.Id);plan=null;c.Refresh();},"flat",!busy),Button("Ничего",()=>{selected.Clear();plan=null;c.Refresh();},"flat",!busy)));foreach(var file in draft.Files.Skip(filePage*25).Take(25))rows.Add(Check(file.Name+" · "+Size(file.Bytes),selected.Contains(file.Id),value=>{if(value)selected.Add(file.Id);else selected.Remove(file.Id);plan=null;c.Refresh();}) with{Enabled=!busy});}
            else if(draft.Files.Count==1)rows.Add(Text(draft.Files[0].Name+" · "+Size(draft.Files[0].Bytes),"supporting"));
            if(draft.Files.Count>25)rows.Add(Row(Button("Предыдущие файлы",()=>{filePage--;c.Refresh();},enabled:!busy&&filePage>0),Button("Следующие файлы",()=>{filePage++;c.Refresh();},enabled:!busy&&(filePage+1)*25<draft.Files.Count)));
            rows.Add(Text("Папка: "+(target?.DisplayName??"не выбрана"),"supporting"));rows.Add(Button("Изменить папку",()=>Run(c,(b,ct)=>b.PickDownloadRootAsync(ct),value=>{target=value;plan=null;}),"flat",!busy));
            if(plan!=null)foreach(var blocker in plan.Blockers)rows.Add(Text(blocker.Message,"error"));
            rows.Add(Button("Скачать выбранное",()=>StartSelected(c),"primary",!busy&&target!=null&&selected.Count>0));
        }
        return Column(rows.ToArray()).WithoutEmptyGroups();
    }
    void StartSelected(IExtensionContext c){
        if(busy||draft==null||target==null||selected.Count==0)return;
        var draftId=draft.Id;var files=selected.ToArray();var root=target.Root;var command=new Command(Guid.NewGuid(),"");
        Run(c,(b,ct)=>DownloadSubmission.SubmitAsync(b.Downloads!,draftId,files,root,command,ct),_=>{draft=null;plan=null;notice="Загрузка добавлена в очередь.";c.Navigate(Home);});
    }
    static string Size(long bytes)=>bytes<1024?bytes+" Б":bytes<1024*1024?(bytes/1024d).ToString("0.##")+" КБ":bytes>=1024*1024*1024?(bytes/1024d/1024/1024).ToString("0.##")+" ГБ":(bytes/1024d/1024).ToString("0.##")+" МБ";
    static string StateName(JobState state)=>state switch{JobState.Queued=>"В очереди",JobState.Downloading=>"Загружается",JobState.Completed=>"Завершено",JobState.Paused=>"На паузе",JobState.Pausing=>"Останавливается",JobState.Cancelling=>"Отменяется",JobState.Cancelled=>"Отменено; полученные данные сохранены",JobState.WaitingNetwork=>"Ожидание сети; можно повторить",JobState.WaitingStorage=>"Ожидание папки или свободного места",JobState.Finalizing=>"Проверка файлов",JobState.Failed=>"Ошибка",_=>"Подготовка"};
}
