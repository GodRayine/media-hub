using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Video;
internal sealed partial class LibraryFeature {
    const string Home="media.video:library.home",Detail="media.video:library.detail";
    LibrarySnapshot snapshot=new([],[],[],false,"");string? folder;string newFolder="",notice="",openRequest="";Fault? error;
    long generation=-1,request;bool busy,loaded,duplicatesOnly;int filePage;CancellationTokenSource? operation;
    public void Register(IExtensionRegistrar r){
        r.AddNavigation(new("media.video:library.nav","media.video:section",Home,"Медиатека",10));
        r.AddPage(new(Home,"media.video:section","Медиатека",Page));r.AddPage(new(Detail,"media.video:section","Сведения о видео",Details));
    }
    void Cancel(){try{operation?.Cancel();}catch(ObjectDisposedException){}}
    static void Refresh(ILibraryContext c){if(c.CurrentPage is Home or Detail or "media.video:playback.player" or "media.video:downloads.home" or "media.video:sites.home")c.Refresh();}
    void Bind(IExtensionContext c){
        if(c is not ILibraryContext bridge||bridge.Library==null||generation==bridge.Scope.Generation)return;
        generation=bridge.Scope.Generation;request++;Cancel();busy=false;loaded=false;snapshot=new([],[],[],false,"");folder=null;openRequest="";filePage=0;boundVideo=Guid.Empty;error=null;
        _=bridge.Scope.RunAsync(async ct=>{
            while(!ct.IsCancellationRequested){var result=await bridge.Library.ReadAsync(ct);bridge.Post(()=>{
                if(!result.Success){error=result.Error;Refresh(bridge);return;}
                var next=result.Value!;bool changed=!loaded||!next.Videos.SequenceEqual(snapshot.Videos)||!next.Groups.SequenceEqual(snapshot.Groups)||!next.Operations.SequenceEqual(snapshot.Operations);
                snapshot=next;loaded=true;if(folder!=null&&!next.Groups.Any(g=>g.Key==folder)&&!next.Videos.Any(v=>folder.StartsWith("media:")&&v.DisplayPath.StartsWith(Path.Combine(next.MediaPath,folder[6..].Replace('/',Path.DirectorySeparatorChar))+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))){folder=null;notice="Выбранная папка удалена. Показаны все видео.";changed=true;}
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
    ViewNode Feedback()=>Column(notice.Length>0?Text(notice,"status"):Column(),error!=null?Text(error.Message,error.Code=="cancelled"?"status":"error"):Column(),busy?Row(Text("Выполняем действие…","status"),Button("Отменить действие",Cancel)):Column());
    void Select(IExtensionContext c,string? key){folder=key;filePage=0;notice="";c.Refresh();}
    static string Size(long bytes)=>bytes<1024?bytes+" Б":bytes<1024*1024?(bytes/1024d).ToString("0.##")+" КБ":bytes>=1024L*1024*1024?(bytes/1024d/1024/1024).ToString("0.##")+" ГБ":(bytes/1024d/1024).ToString("0.##")+" МБ";
    static string Episode(LibraryVideo v)=>v.Metadata.Episode.HasValue?"S"+(v.Metadata.Season??1).ToString("D2")+"E"+v.Metadata.Episode.Value.ToString("D2"):v.Metadata.Season.HasValue?"Сезон "+v.Metadata.Season:v.Metadata.Year?.ToString()??"";
    static string Progress(LibraryVideo v)=>v.Progress is {Watched:true}?"Просмотрено":v.Progress is {PositionMs:>0} p?"Продолжить с "+TimeSpan.FromMilliseconds(p.PositionMs).ToString(@"hh\:mm\:ss"):"Ещё не просмотрено";
}
