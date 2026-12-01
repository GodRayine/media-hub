using MediaHub.Application.Contracts;
namespace MediaHub.Hosting;
public sealed class ScopedMediaDirectory(IManagedCapabilityScope scope,IMediaDirectory service) : IMediaDirectory {
    async ValueTask<Result<T>> Run<T>(Right right,string area,Func<CancellationToken,ValueTask<Result<T>>> action,CancellationToken ct){
        if(!scope.Allows(new(right,area)))return Result<T>.Fail("permission-denied","Нет доступа к медиакаталогу.");Result<T>? result=null;
        try{await scope.RunAsync(async stop=>{using var linked=CancellationTokenSource.CreateLinkedTokenSource(stop,ct);result=await action(linked.Token);});return scope.IsCurrent?result!:Result<T>.Fail("module-unavailable","Расширение отключено.");}
        catch(OperationCanceledException){return Result<T>.Fail("cancelled","Операция отменена.");}
    }
    public ValueTask<Result<MediaDirectorySnapshot>> ReadAsync(string? folder,CancellationToken ct)=>Run(Right.LibraryRead,"media",c=>service.ReadAsync(folder,c),ct);
    public ValueTask<Result<MediaFolder>> CreateFolderAsync(string name,CancellationToken ct)=>Run(Right.LibraryWrite,"media",c=>service.CreateFolderAsync(name,c),ct);
    public ValueTask<Result<RootInfo>> DownloadTargetAsync(string? folder,CancellationToken ct)=>Run(Right.DownloadCreate,"local",c=>service.DownloadTargetAsync(folder,c),ct);
}
