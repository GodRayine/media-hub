using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
namespace MediaHub.Extensions.Video;

// State is read/written on the UI dispatcher. Only immutable request inputs
// cross into the broker; late completions cannot replace a newer request.
internal sealed class SourceSession {
    public Page<SearchItem>? Results;
    public SourceReleaseDetails? Details;
    public Fault? Error;
    public bool Loading;
    public string Query="",LastQuery="";
    public int EpisodePage;
    long generation=-1,request;
    CancellationTokenSource? active;
    public void Bind(IExtensionContext context){
        if(context is IScopedExtensionContext scoped&&generation!=scoped.Scope.Generation){Cancel();generation=scoped.Scope.Generation;Results=null;Details=null;Error=null;Loading=false;EpisodePage=0;}
    }
    void Cancel(){request++;try{active?.Cancel();}catch(ObjectDisposedException){}active=null;}
    public void Stop(IExtensionContext context){Cancel();Loading=false;Error=new("cancelled","Запрос отменён.",false);context.Refresh();}
    public void Search(IExtensionContext context,string? cursor=null){
        var text=cursor is null?Query:LastQuery;LastQuery=text;
        Begin(context,source=>source.SearchAsync(new(text,cursor,10),active!.Token),value=>{Results=value;Details=null;});
    }
    public void Open(IExtensionContext context,ReleaseRef release){
        Details=null;
        Begin(context,source=>((ISourceDetails)source).GetReleaseAsync(release,active!.Token),value=>{Details=value;EpisodePage=0;},
            ()=>context.Navigate("media.video:sites.release",new Dictionary<string,string>{{"releaseId",release.ExternalId},{"releaseVersion",release.Version}}));
    }
    void Begin<T>(IExtensionContext context,Func<ISourceProvider,ValueTask<Result<T>>> operation,Action<T> apply,Action? navigate=null){
        Cancel();Error=null;Loading=true;var serial=request;
        if(context is not ISourceExtensionContext bridge){Loading=false;Error=new("unsupported","Обновите приложение для работы с источниками.",false);context.Refresh();return;}
        ISourceProvider source;
        try{source=bridge.GetSource("aniliberty");}catch(UnauthorizedAccessException){Loading=false;Error=new("permission-denied","Доступ к AniLiberty не разрешён.",false);context.Refresh();return;}
        active=new();var own=active;
        // Invoke before yielding: the cancellation token belongs to this request,
        // never to the mutable active field of a later search.
        ValueTask<Result<T>> pending=operation(source);
        if(navigate!=null)navigate();else context.Refresh();
        _=CompleteAsync();
        async Task CompleteAsync(){
            Result<T> result;
            try{result=await pending.ConfigureAwait(false);}catch(Exception error)when(error is not OutOfMemoryException){result=Result<T>.Fail("internal","Не удалось получить данные источника.");}
            finally{own.Dispose();}
            bridge.Post(()=>{if(serial!=request)return;active=null;Loading=false;if(result.Success){apply(result.Value!);Error=null;}else Error=result.Error;context.Refresh();});
        }
    }
}
