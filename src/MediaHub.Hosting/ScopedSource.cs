using MediaHub.Application.Contracts;
namespace MediaHub.Hosting;

/// <summary>One authorized provider lease per extension generation.</summary>
public sealed class ScopedSource : ISourceProvider,ISourceDetails,ISourceLinks,IAsyncDisposable {
    readonly IManagedCapabilityScope scope;
    readonly ISourceProvider provider;
    readonly Grant grant;
    public ScopedSource(IManagedCapabilityScope scope,string sourceId,ISourceProvider provider){this.scope=scope;this.provider=provider;grant=new(Right.SourceHttp,sourceId);}
    async ValueTask<Result<T>> Run<T>(Func<CancellationToken,ValueTask<Result<T>>> action,CancellationToken cancellation){
        if(!scope.IsCurrent)return Result<T>.Fail("module-unavailable","Расширение отключено.");
        if(!scope.Allows(grant))return Result<T>.Fail("permission-denied","Источник недоступен этому расширению.");
        Result<T>? result=null;
        try{
            await scope.RunAsync(async stopping=>{using var linked=CancellationTokenSource.CreateLinkedTokenSource(stopping,cancellation);result=await action(linked.Token);});
            return scope.IsCurrent?result!:Result<T>.Fail("module-unavailable","Расширение отключено.");
        }catch(OperationCanceledException){return Result<T>.Fail("cancelled","Запрос отменён.");}
        catch(InvalidOperationException)when(!scope.IsCurrent){return Result<T>.Fail("module-unavailable","Расширение отключено.");}
        catch(Exception error)when(error is not OutOfMemoryException){return Result<T>.Fail("internal","Не удалось получить данные источника.");}
    }
    public ValueTask<Result<Page<SearchItem>>> SearchAsync(SourceQuery query,CancellationToken cancellation)=>Run(ct=>provider.SearchAsync(query,ct),cancellation);
    public ValueTask<Result<IReadOnlyList<DownloadOption>>> OptionsAsync(ReleaseRef release,CancellationToken cancellation)=>Run(ct=>provider.OptionsAsync(release,ct),cancellation);
    public ValueTask<Result<SourceReleaseDetails>> GetReleaseAsync(ReleaseRef release,CancellationToken cancellation)=>provider is ISourceDetails details?Run(ct=>details.GetReleaseAsync(release,ct),cancellation):ValueTask.FromResult(Result<SourceReleaseDetails>.Fail("unsupported","Карточки недоступны для этого источника."));
    public ValueTask<Result<IReadOnlyList<SourceLink>>> LinksAsync(ReleaseRef release,CancellationToken cancellation)=>provider is ISourceLinks links?Run(ct=>links.LinksAsync(release,ct),cancellation):ValueTask.FromResult(Result<IReadOnlyList<SourceLink>>.Fail("unsupported","Источник не предоставляет ссылки."));
    public async ValueTask DisposeAsync(){if(provider is IAsyncDisposable asyncDisposable)await asyncDisposable.DisposeAsync();else if(provider is IDisposable disposable)disposable.Dispose();}
}
