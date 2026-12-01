using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Video;
internal sealed class OrganizationFeature {
    const string Home="media.video:organization.home",Import="media.video:organization.import",Plan="media.video:organization.plan",Section="media.video:section";
    ImportSource? source;ImportPlan? plan;ImportReceipt? receipt;ImportProgress? progress;Fault? error;
    string name="";string? folder,receiptFolder;string[] folders=[];int filePage;long generation=-1,request;bool busy;CancellationTokenSource? operation;
    public void Register(IExtensionRegistrar r){
        r.AddNavigation(new("media.video:organization.nav",Section,Home,"Организация",30));
        r.AddPage(new(Home,Section,"Организация файлов",c=>Column(Text("Организация видеофайлов","h1"),
            Text("Скопируйте локальные видео в медиакаталог. Исходные файлы сохранятся.","muted"),Button("Импортировать видео",()=>c.Navigate(Import),"primary"),
            Text("Названия, серии, обложки и размещение настраиваются в сведениях о видео в медиатеке.","muted"),Button("В медиатеку",()=>c.Navigate("media.video:library.home")))));
        r.AddPage(new(Import,Section,"Добавление файлов",ImportPage));
        r.AddPage(new(Plan,Section,"План размещения",PlanPage));
        r.AddAction(new("media.video:organization.add","media.video:section:add","Добавить",(c,a)=>c.Navigate(Import)));
        r.AddAction(new("media.video:organization.plan-action","video.organization","Организовать файлы",(c,a)=>c.Navigate(Plan,a)));
    }
    static void Refresh(IMediaImportContext c){if(c.CurrentPage is Import or Plan)c.Refresh();}
    void Cancel(){try{operation?.Cancel();}catch(ObjectDisposedException){}}
    void Bind(IExtensionContext c){
        if(c is not IMediaImportContext b||b.Imports==null||generation==b.Scope.Generation)return;
        generation=b.Scope.Generation;request++;Cancel();busy=false;source=null;plan=null;receipt=null;receiptFolder=null;progress=null;error=null;folders=[];folder=null;filePage=0;
        if(b.MediaDirectory is {} directory)_=b.Scope.RunAsync(async ct=>{var result=await directory.ReadAsync(null,ct);b.Post(()=>{if(result.Success){folders=result.Value!.Folders.Select(f=>f.Name).ToArray();Refresh(b);}});});
    }
    void Run<T>(IExtensionContext c,Func<IMediaImportContext,CancellationToken,ValueTask<Result<T>>> work,Action<T> apply){
        if(c is not IMediaImportContext b||b.Imports==null){error=new("unsupported","Импорт недоступен в этом профиле.",false);c.Refresh();return;}
        Cancel();var own=CancellationTokenSource.CreateLinkedTokenSource(b.Scope.Stopping);operation=own;long ticket=++request;busy=true;error=null;c.Refresh();
        _=b.Scope.RunAsync(async _=>{
            Result<T> result;try{result=await work(b,own.Token);}catch(OperationCanceledException){result=Result<T>.Fail("cancelled","Импорт отменён.");}
            catch(Exception e)when(e is not OutOfMemoryException){result=Result<T>.Fail("internal","Не удалось выполнить импорт. Повторите попытку.",true);}
            finally{own.Dispose();}
            b.Post(()=>{if(ticket!=request)return;operation=null;busy=false;if(result.Success)apply(result.Value!);else error=result.Error;Refresh(b);});
        });
    }
    ViewNode Feedback()=>error!=null?Text(error.Message,error.Code=="cancelled"?"status":"error"):Column();
    ViewNode ImportPage(IExtensionContext c){
        Bind(c);bool available=c is IMediaImportContext b&&b.Imports!=null;var options=new[]{"Media (корень)"}.Concat(folders.Select(f=>"Папка: "+f)).ToArray();
        return Column(Text("Добавление видео","h1"),Text("Шаг 1 из 2 · выберите источник и назначение. Копируются только видео; прочие файлы остаются в источнике.","muted"),
            Button(source==null?"Выбрать файл или папку":"Выбрать другой источник",()=>Run(c,(b,ct)=>b.PickImportSourceAsync(ct),value=>{source=value;name=value.IsDirectory?value.Name:Path.GetFileNameWithoutExtension(value.Name);plan=null;receipt=null;}),enabled:available&&!busy),
            Text(source?.Name??"Источник не выбран","title"),Select("Папка медиакаталога",options,folder==null?options[0]:"Папка: "+folder,value=>{folder=value==options[0]?null:value[7..];plan=null;receipt=null;}) with {Enabled=!busy},
            Input("Имя новой папки",name,value=>{name=value;plan=null;receipt=null;}) with {Enabled=!busy},Text("Внутри выбранной папки появится новая папка импорта. Её полный путь и список файлов будут показаны перед копированием.","muted"),Feedback(),
            busy?Column(Text("Выбираем источник…","status"),Button("Отменить действие",Cancel)):Column(),
            Row(Button("Проверить импорт",()=>{plan=null;receipt=null;filePage=0;c.Navigate(Plan);Run(c,(b,ct)=>b.Imports!.PreviewAsync(source!.Id,folder,name.Trim(),ct),value=>plan=value);},"primary",available&&!busy&&source!=null&&name.Trim().Length>0),Button("Назад",()=>c.Navigate(Home),"flat",!busy)));
    }
    async ValueTask<Result<ImportReceipt>> Commit(IMediaImportContext b,CancellationToken ct){
        var current=plan!;var pending=b.Imports!.CommitAsync(current.Id,current.Digest,ct).AsTask();
        while(!pending.IsCompleted&&!ct.IsCancellationRequested){var status=await b.Imports.ProgressAsync(current.Id,ct);if(status.Success)b.Post(()=>{progress=status.Value;Refresh(b);});await Task.WhenAny(pending,Task.Delay(200,ct));}
        return await pending;
    }
    ViewNode PlanPage(IExtensionContext c){
        Bind(c);var rows=new List<ViewNode>{Text("Проверка импорта","h1"),Text("Шаг 2 из 2 · проверьте назначение и файлы. Существующее содержимое не перезаписывается.","muted"),Feedback()};
        if(busy){rows.Add(Text(plan==null?"Проверяем файлы и считаем контрольные суммы. Большие видео могут потребовать времени.":progress?.State=="verifying"?"Проверяем записанную копию…":"Копируем видео…","status"));if(progress!=null)rows.Add(Progress(progress.TotalBytes>0?100d*progress.CopiedBytes/progress.TotalBytes:0,Size(progress.CopiedBytes)+" / "+Size(progress.TotalBytes)));rows.Add(Button("Отменить импорт",Cancel));}
        if(receipt!=null){rows.Add(Frame(Text("Импорт завершён","h2"),Text("Добавлено файлов: "+receipt.Added+" · уже были в назначении: "+receipt.Skipped,"status"),Text(receipt.Destination,"small"),Button("Открыть добавленные видео",()=>c.Navigate("media.video:library.home",new Dictionary<string,string>{{"folder",receiptFolder??""},{"request",receipt.Plan.ToString()}}),"primary")));}
        else if(plan!=null){
            rows.Add(Text(plan.Destination,"small"));rows.Add(Text("Видео: "+plan.Files.Count+" · размер: "+Size(plan.Bytes),"metric"));foreach(var blocker in plan.Blockers)rows.Add(Text(blocker.Message,"error"));
            foreach(var file in plan.Files.Skip(filePage*25).Take(25))rows.Add(Frame(Text(file.RelativeName,"title"),Text(Size(file.Bytes)+" · "+(file.Identical?"Уже есть — пропуск":"Будет скопирован"),"label")));
            if(plan.Files.Count>25)rows.Add(Row(Button("Предыдущие файлы",()=>{filePage--;c.Refresh();},enabled:!busy&&filePage>0),Button("Следующие файлы",()=>{filePage++;c.Refresh();},enabled:!busy&&(filePage+1)*25<plan.Files.Count)));
            rows.Add(Text("План действует 15 минут. Исходные файлы сохранятся.","muted"));rows.Add(Button(plan.Files.All(f=>f.Identical)?"Подтвердить без копирования":"Скопировать в медиатеку",()=>{receiptFolder=folder??name.Trim();progress=null;Run(c,Commit,value=>receipt=value);},"primary",!busy&&plan.Blockers.Count==0));
        }else if(!busy)rows.Add(Text("Выберите источник и постройте план импорта.","muted"));
        if(!busy)rows.Add(Button("Изменить выбор",()=>c.Navigate(Import),"flat"));return Column(rows.ToArray());
    }
    static string Size(long bytes)=>bytes>=1024L*1024*1024?(bytes/1024d/1024/1024).ToString("0.##")+" ГБ":(bytes/1024d/1024).ToString("0.##")+" МБ";
}
