using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Video;
internal sealed partial class LibraryFeature {
    const string Home="media.video:library.home",Detail="media.video:library.detail";
    LibrarySnapshot snapshot=new([],[],[],false,"");string? folder;string newFolder="",notice="",openRequest="";Fault? error;
    long generation=-1,request;bool busy,loaded,duplicatesOnly;int filePage,folderPage;CancellationTokenSource? operation;
    public void Register(IExtensionRegistrar r){
        r.AddNavigation(new("media.video:library.nav","media.video:section",Home,"Медиатека",10));
        r.AddPage(new(Home,"media.video:section","Медиатека",Page));r.AddPage(new(Detail,"media.video:section","Сведения о видео",Details));
    }
    void Cancel(){try{operation?.Cancel();}catch(ObjectDisposedException){}}
    static void Refresh(ILibraryContext c){if(c.CurrentPage is Home or Detail)c.Refresh();}
    void Bind(IExtensionContext c){
        if(c is not ILibraryContext bridge||bridge.Library==null||generation==bridge.Scope.Generation)return;
        generation=bridge.Scope.Generation;request++;Cancel();busy=false;loaded=false;snapshot=new([],[],[],false,"");folder=null;openRequest="";filePage=0;folderPage=0;boundVideo=Guid.Empty;error=null;
        _=bridge.Scope.RunAsync(async ct=>{
            while(!ct.IsCancellationRequested){var result=await bridge.Library.ReadAsync(ct);bridge.Post(()=>{
                if(!result.Success){error=result.Error;Refresh(bridge);return;}
                var next=result.Value!;bool changed=!loaded||!next.Videos.SequenceEqual(snapshot.Videos)||!next.Groups.SequenceEqual(snapshot.Groups)||!next.Operations.SequenceEqual(snapshot.Operations)||next.Scanning!=snapshot.Scanning||next.Status!=snapshot.Status;
                snapshot=next;loaded=true;if(folder!=null&&!next.Groups.Any(g=>g.Key==folder)){folder=null;notice="Выбранная папка удалена. Показаны все видео.";changed=true;}
                if(changed)Refresh(bridge);
            });await Task.Delay(750,ct);}
        });
    }
    void Run<T>(IExtensionContext c,Func<ILibraryContext,CancellationToken,ValueTask<Result<T>>> work,Action<T>? apply=null){
        if(c is not ILibraryContext b||b.Library==null){error=new("unsupported","Каталог недоступен в этом профиле.",false);c.Refresh();return;}
        Cancel();var own=CancellationTokenSource.CreateLinkedTokenSource(b.Scope.Stopping);operation=own;long ticket=++request;busy=true;error=null;c.Refresh();
        _=b.Scope.RunAsync(async _=>{
            Result<T> result;try{result=await work(b,own.Token);}catch(OperationCanceledException){result=Result<T>.Fail("cancelled","Действие отменено.");}catch(Exception e)when(e is not OutOfMemoryException){result=Result<T>.Fail("internal","Не удалось выполнить действие. Повторите попытку.",true);}finally{own.Dispose();}
            var refreshed=await b.Library.ReadAsync(b.Scope.Stopping);b.Post(()=>{if(ticket!=request)return;operation=null;busy=false;if(refreshed.Success){snapshot=refreshed.Value!;loaded=true;}if(result.Success)apply?.Invoke(result.Value!);else error=result.Error;Refresh(b);});
        });
    }
    ViewNode Feedback()=>Column(error!=null?Text(error.Message,error.Code=="cancelled"?"status":"error"):Column(),busy?Row(Text("Выполняем действие…","status"),Button("Отменить действие",Cancel)):Column());
    void Select(IExtensionContext c,string? key){folder=key;filePage=0;notice="";c.Refresh();}
    void Open(IExtensionContext c,LibraryVideo video)=>c.Navigate(Detail,new Dictionary<string,string>{{"id",video.Id.ToString()}});
    static string Size(long bytes)=>bytes>=1024L*1024*1024?(bytes/1024d/1024/1024).ToString("0.##")+" ГБ":(bytes/1024d/1024).ToString("0.##")+" МБ";
    static string Episode(LibraryVideo v)=>v.Metadata.Episode.HasValue?"S"+(v.Metadata.Season??1).ToString("D2")+"E"+v.Metadata.Episode.Value.ToString("D2"):v.Metadata.Season.HasValue?"Сезон "+v.Metadata.Season:v.Metadata.Year?.ToString()??"";
    static string Progress(LibraryVideo v)=>v.Progress is {Watched:true}?"Просмотрено":v.Progress is {PositionMs:>0} p?"Продолжить с "+TimeSpan.FromMilliseconds(p.PositionMs).ToString(@"hh\:mm\:ss"):"Ещё не просмотрено";
    ViewNode VideoCard(IExtensionContext c,LibraryVideo v)=>Frame(v.Metadata.CoverKey.Length>0?MediaCover(v.Metadata.CoverKey,"Обложка: "+v.Metadata.Title):Column(),Text(v.Metadata.Title,"title"),Text(Episode(v),"label"),Text(Progress(v),"status"),Text(v.FileName,"small"),Text(Size(v.Bytes)+(v.Availability!="available"?" · "+(v.Availability=="missing"?"Файл отсутствует":"Папка или файл недоступны"):v.Copies>1?" · копий: "+v.Copies:""),"status"),Button("Сведения: "+v.FileName,()=>Open(c,v)));
    ViewNode Page(IExtensionContext c){
        Bind(c);boundVideo=Guid.Empty;bool available=c is ILibraryContext b&&b.Library!=null;
        if(c.Arguments.TryGetValue("request",out var open)&&open!=openRequest){openRequest=open;folder=c.Arguments.TryGetValue("folder",out var chosen)?"media:"+chosen:null;filePage=0;}
        var rows=new List<ViewNode>{Text("Медиатека","h1"),Text("Каталог ваших видео. Папки Media и завершённые загрузки обнаруживаются автоматически.","muted"),
            Row(Button("Обновить папки",()=>Run(c,(b,ct)=>b.Library!.RefreshAsync(false,ct)),enabled:available&&!busy),Button("Проверить файлы",()=>Run(c,(b,ct)=>b.Library!.RefreshAsync(true,ct)),enabled:available&&!busy),Button("Открыть загрузки",()=>c.Navigate("media.video:downloads.home"),"primary")),Feedback()};
        if(snapshot.MediaPath.Length>0)rows.Add(Text(snapshot.MediaPath,"small"));
        var groups=snapshot.Groups.ToArray();folderPage=Math.Clamp(folderPage,0,Math.Max(0,(groups.Length-1)/25));var buttons=new List<ViewNode>{Button("Все видео",()=>Select(c,null),folder==null?"active":"flat")};
        buttons.AddRange(groups.Skip(folderPage*25).Take(25).Select(g=>Button(g.Name,()=>Select(c,g.Key),folder==g.Key?"active":"flat")));rows.Add(Row(buttons.ToArray()));
        if(groups.Length>25)rows.Add(Row(Button("Предыдущие папки",()=>{folderPage--;c.Refresh();},enabled:folderPage>0),Button("Следующие папки",()=>{folderPage++;c.Refresh();},enabled:(folderPage+1)*25<groups.Length)));
        rows.Add(Check("Только дубликаты",duplicatesOnly,value=>{duplicatesOnly=value;filePage=0;c.Refresh();}));if(notice.Length>0)rows.Add(Text(notice,"status"));if(snapshot.Status.Length>0)rows.Add(Text(snapshot.Status,"status"));
        if(!available)rows.Add(Text("Медиакаталог недоступен в этом профиле.","muted"));else if(!loaded)rows.Add(Text("Читаем сохранённый каталог…","status"));else{
            var videos=snapshot.Videos.Where(v=>(folder==null||v.Group==folder)&&(!duplicatesOnly||v.Copies>1)&&(string.IsNullOrWhiteSpace(c.Search)||(v.Metadata.Title+" "+v.FileName+" "+Episode(v)).Contains(c.Search,StringComparison.CurrentCultureIgnoreCase))).OrderBy(v=>v.Metadata.Title,StringComparer.CurrentCultureIgnoreCase).ThenBy(v=>v.Metadata.Year).ThenBy(v=>v.Metadata.Season).ThenBy(v=>v.Metadata.Episode).ThenBy(v=>v.FileName).ToArray();
            filePage=Math.Clamp(filePage,0,Math.Max(0,(videos.Length-1)/25));rows.Add(Text(folder==null?"Все видео":groups.FirstOrDefault(g=>g.Key==folder)?.Name??"Папка","h2"));
            if(videos.Length==0)rows.Add(Frame(Text(c.Search.Length>0||duplicatesOnly?"Видео не найдены":"Здесь пока нет видео","h2"),Text("Добавьте существующие видео через «Добавить» или загрузите их в Media. Файлы не удаляются при пропаже папки.","muted")));
            string previous="";foreach(var video in videos.Skip(filePage*25).Take(25)){
                if(video.Metadata.Episode.HasValue&&!previous.Equals(video.Metadata.Title+"|"+video.Metadata.Year,StringComparison.OrdinalIgnoreCase)){rows.Add(Row(Text(video.Metadata.Title,"h2"),Button("Серии: "+video.Metadata.Title,()=>c.Navigate(Detail,new Dictionary<string,string>{{"series",video.Metadata.Title},{"year",video.Metadata.Year?.ToString()??""}}))));previous=video.Metadata.Title+"|"+video.Metadata.Year;}
                rows.Add(VideoCard(c,video));
            }
            if(videos.Length>25)rows.Add(Row(Button("Предыдущие видео",()=>{filePage--;c.Refresh();},enabled:filePage>0),Text((filePage+1)+" / "+((videos.Length+24)/25),"label"),Button("Следующие видео",()=>{filePage++;c.Refresh();},enabled:(filePage+1)*25<videos.Length)));
        }
        rows.Add(Frame(Text("Новая папка медиакаталога","h2"),Input("Название новой папки",newFolder,value=>newFolder=value),Button("Создать папку",()=>Run(c,(b,ct)=>b.MediaDirectory!.CreateFolderAsync(newFolder.Trim(),ct),created=>{newFolder="";folder="media:"+created.Name;}),enabled:available&&!busy)));
        if(snapshot.Operations.Count>0){rows.Add(Text("Восстановление файлов","h2"));foreach(var op in snapshot.Operations)rows.Add(Frame(Text(op.Name,"title"),Text(op.Message,"status"),Row(op.CanResume?Button("Продолжить: "+op.Name,()=>Run(c,(b,ct)=>b.Library!.ResumeAsync(op.Id,false,ct)),enabled:!busy):Column(),op.CanRestore?Button("Восстановить: "+op.Name,()=>Run(c,(b,ct)=>b.Library!.ResumeAsync(op.Id,true,ct)),enabled:!busy):Column(),op.Kind=="import"?Button("Повторить импорт",()=>c.Navigate("media.video:organization.import")):Column())));}
        return Column(rows.ToArray());
    }
}
