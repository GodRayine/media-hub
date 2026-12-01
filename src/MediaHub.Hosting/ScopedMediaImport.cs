using MediaHub.Application.Contracts;
namespace MediaHub.Hosting;
public sealed class ScopedMediaImport(IManagedCapabilityScope scope,ILocalMediaImport service) : ILocalMediaImport {
    async ValueTask<Result<T>> Run<T>(bool write,Func<CancellationToken,ValueTask<Result<T>>> action,CancellationToken ct){
        if(!scope.Allows(new(Right.FileRead,"import"))||write&&!scope.Allows(new(Right.LibraryWrite,"media")))return Result<T>.Fail("permission-denied","Нет доступа к импорту видео.");Result<T>? result=null;
        try{await scope.RunAsync(async stop=>{using var linked=CancellationTokenSource.CreateLinkedTokenSource(stop,ct);result=await action(linked.Token);});return scope.IsCurrent?result!:Result<T>.Fail("module-unavailable","Расширение отключено.");}
        catch(OperationCanceledException){return Result<T>.Fail("cancelled","Импорт отменён.");}
    }
    public ValueTask<Result<ImportPlan>> PreviewAsync(Guid source,string? folder,string name,CancellationToken ct)=>Run(true,c=>service.PreviewAsync(source,folder,name,c),ct);
    public ValueTask<Result<ImportReceipt>> CommitAsync(Guid plan,string digest,CancellationToken ct)=>Run(true,c=>service.CommitAsync(plan,digest,c),ct);
    public ValueTask<Result<ImportProgress>> ProgressAsync(Guid plan,CancellationToken ct)=>Run(false,c=>service.ProgressAsync(plan,c),ct);
}
