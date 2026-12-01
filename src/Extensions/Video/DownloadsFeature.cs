using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Video;
internal sealed class DownloadsFeature {
    const string Home="media.video:downloads.home",Plan="media.video:downloads.plan",Section="media.video:section";
    IReadOnlyList<DownloadEntry> jobs=[];DownloadDraft? draft;DownloadPlan? plan;RootInfo? target;Fault? error;
    readonly HashSet<string> selected=[];string address="",key="",active="1",down="0",up="128";long generation=-1,serial;int filePage;bool busy;CancellationTokenSource? operation;
    public void Register(IExtensionRegistrar r){
        r.AddNavigation(new("media.video:downloads.nav",Section,Home,"Загрузки",25));
        r.AddPage(new(Home,Section,"Загрузки",Queue));r.AddPage(new(Plan,Section,"Выбор загрузки",Selection));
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
    ViewNode Feedback(IExtensionContext c)=>busy?Frame(Text("Получаем и проверяем данные…","status"),Button("Отменить действие",()=>operation?.Cancel())):error!=null?Text(error.Message,error.Code=="cancelled"?"muted":"error"):Column();
    void Run<T>(IExtensionContext c,Func<IDownloadExtensionContext,CancellationToken,ValueTask<Result<T>>> work,Action<T> apply){
        if(c is not IDownloadExtensionContext bridge||bridge.Downloads==null){error=new("unsupported","Профиль загрузок недоступен.",true);c.Refresh();return;}
        Cancel();operation=CancellationTokenSource.CreateLinkedTokenSource(bridge.Scope.Stopping);var own=operation;long request=++serial;busy=true;error=null;c.Refresh();
        var pending=work(bridge,own.Token);_=Complete();
        async Task Complete(){Result<T> result;try{result=await pending;}catch(OperationCanceledException){result=Result<T>.Fail("cancelled","Действие отменено.");}catch(Exception e)when(e is not OutOfMemoryException){result=Result<T>.Fail("internal","Не удалось выполнить действие. Повторите попытку.",true);}
            own.Dispose();bridge.Post(()=>{if(serial!=request)return;busy=false;operation=null;if(result.Success)apply(result.Value!);else error=result.Error;c.Refresh();});}
    }
    void Prepare(IExtensionContext c,DownloadRequest request){draft=null;plan=null;selected.Clear();Run(c,(b,ct)=>b.Downloads!.PrepareAsync(request,ct),value=>{draft=value;filePage=0;foreach(var f in value.Files)selected.Add(f.Id);});}
    ViewNode Queue(IExtensionContext c){
        Bind(c);var rows=new List<ViewNode>{Text("Загрузки","h1"),Text("Торренты, magnet и прямые HTTPS-ссылки. Неполные файлы хранятся отдельно.","muted"),
            Input("Ссылка: HTTPS, .torrent или magnet",address,v=>address=v),Button("Разобрать ссылку",()=>{key="direct";c.Navigate(Plan);Prepare(c,new(Address:address));},"primary",!busy),Feedback(c)};
        if(jobs.Count==0)rows.Add(Frame(Text("Заданий пока нет","h2"),Text("Вставьте magnet или HTTPS-ссылку на торрент/файл.","muted"),Button("Открыть сайты",()=>c.Navigate("media.video:sites.home"))));
        foreach(var entry in jobs){var j=entry.Job;var actions=new List<ViewNode>();
            if(j.State is JobState.Queued or JobState.Downloading or JobState.Resolving)actions.Add(Button("Пауза",()=>Control(c,j,"pause"),enabled:!busy));
            if(j.State is JobState.Paused or JobState.Failed or JobState.WaitingNetwork or JobState.WaitingStorage)actions.Add(Button("Продолжить",()=>Control(c,j,"resume"),enabled:!busy));
            if(j.State is not (JobState.Completed or JobState.Cancelled or JobState.Cancelling))actions.Add(Button("Отменить загрузку",()=>Control(c,j,"cancel"),enabled:!busy));
            rows.Add(Frame(Text(entry.Title,"title"),Text(StateName(j.State),"status"),Progress(j.Total>0?100d*j.Received/j.Total.Value:0,Size(j.Received)+" / "+Size(j.Total??0)),Text(entry.Destination,"small"),j.Error!=null?Text(j.Error.Message,"error"):Column(),Row(actions.ToArray())));
        }
        rows.Add(Text("Ограничения очереди","h2"));rows.Add(Text("Скорости в КиБ/с. 0 загрузки — без лимита. Пауза освобождает место для следующего задания; отмена сохраняет уже полученные данные.","muted"));
        rows.Add(Input("Одновременно заданий (1–4)",active,v=>active=v));rows.Add(Input("Лимит загрузки, КиБ/с",down,v=>down=v));rows.Add(Input("Лимит отдачи, КиБ/с",up,v=>up=v));
        rows.Add(Button("Сохранить ограничения",()=>{if(!int.TryParse(active,out var a)||!int.TryParse(down,out var d)||!int.TryParse(up,out var u)){error=new("invalid-input","Введите целые значения ограничений.",false);c.Refresh();return;}Run(c,(b,ct)=>b.Downloads!.LimitsAsync(new(a,d,u),ct),_=>{});},enabled:!busy));
        return Column(rows.ToArray());
    }
    void Control(IExtensionContext c,Job job,string action)=>Run(c,(b,ct)=>b.Downloads!.ControlAsync(new(Guid.NewGuid(),job.Version),job.Id,action,ct),_=>{});
    ViewNode Selection(IExtensionContext c){
        Bind(c);var args=c.Arguments;var incoming=args.TryGetValue("address",out var candidate)?candidate:args.GetValueOrDefault("releaseId","")+"/"+args.GetValueOrDefault("optionId","");
        if(incoming!="/"&&key!=incoming){key=incoming;draft=null;plan=null;selected.Clear();}
        var rows=new List<ViewNode>{Text("Выбор загрузки","h1"),Button("К очереди",()=>c.Navigate(Home),"flat"),Feedback(c)};
        if(draft==null){rows.Add(Text("Сначала получите настоящий список файлов. Это не запускает скачивание.","muted"));
            if(args.TryGetValue("address",out var url))rows.Add(Button("Получить файлы",()=>Prepare(c,new(Address:url)),"primary",!busy));
            else rows.Add(Button("Ввести ссылку",()=>c.Navigate(Home)));
        }else{
            rows.Add(Text(draft.Title,"title"));rows.Add(Text("Файлы: "+draft.Files.Count+" · выбрано: "+selected.Count,"label"));rows.Add(Row(Button("Выбрать все",()=>{foreach(var f in draft.Files)selected.Add(f.Id);plan=null;c.Refresh();}),Button("Снять выбор",()=>{selected.Clear();plan=null;c.Refresh();})));foreach(var file in draft.Files.Skip(filePage*25).Take(25))rows.Add(Check(file.Name+" · "+Size(file.Bytes),selected.Contains(file.Id),value=>{if(value)selected.Add(file.Id);else selected.Remove(file.Id);plan=null;c.Refresh();}));
            rows.Add(Row(Button("Предыдущие файлы",()=>{filePage--;c.Refresh();},enabled:filePage>0),Button("Следующие файлы",()=>{filePage++;c.Refresh();},enabled:(filePage+1)*25<draft.Files.Count)));
            rows.Add(Text(target?.DisplayName??"Папка не выбрана","small"));rows.Add(Button("Выбрать папку",()=>Run(c,(b,ct)=>b.PickDownloadRootAsync(ct),value=>{target=value;plan=null;}),enabled:!busy));
            rows.Add(Button("Проверить выбор",()=>Run(c,(b,ct)=>b.Downloads!.PlanAsync(draft.Id,selected.ToArray(),target!.Root,ct),value=>plan=value),enabled:!busy&&target!=null&&selected.Count>0));
            if(plan!=null){rows.Add(Text("Будет загружено: "+Size(plan.Bytes??0),"metric"));foreach(var blocker in plan.Blockers)rows.Add(Text(blocker.Message,"error"));}
            var command=Guid.NewGuid();rows.Add(Button("Добавить в очередь",()=>Run(c,(b,ct)=>b.Downloads!.EnqueueAsync(new(command,""),plan!.Id,plan.Digest,ct),_=>{draft=null;plan=null;c.Navigate(Home);}),"primary",!busy&&plan!=null&&plan.Blockers.Count==0));
        }
        return Column(rows.ToArray());
    }
    static string Size(long bytes)=>bytes>=1024*1024*1024?(bytes/1024d/1024/1024).ToString("0.##")+" ГБ":(bytes/1024d/1024).ToString("0.##")+" МБ";
    static string StateName(JobState state)=>state switch{JobState.Queued=>"В очереди",JobState.Downloading=>"Загружается",JobState.Completed=>"Завершено",JobState.Paused=>"На паузе",JobState.Pausing=>"Останавливается",JobState.Cancelling=>"Отменяется",JobState.Cancelled=>"Отменено; полученные данные сохранены",JobState.WaitingNetwork=>"Ожидание сети; можно повторить",JobState.WaitingStorage=>"Ожидание папки или свободного места",JobState.Finalizing=>"Проверка файлов",JobState.Failed=>"Ошибка",_=>"Подготовка"};
}
