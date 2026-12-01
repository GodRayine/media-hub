using MediaHub.Application.Contracts;
namespace MediaHub.Hosting;
public sealed class ScopedDownloads(IManagedCapabilityScope scope,IDownloadWorkspace service):IDownloadWorkspace {
    async ValueTask<Result<T>> Run<T>(Right right,Func<CancellationToken,ValueTask<Result<T>>> action,CancellationToken ct){
        if(!scope.Allows(new(right,"local")))return Result<T>.Fail("permission-denied","Нет доступа к загрузкам.");Result<T>? result=null;
        try{await scope.RunAsync(async stop=>{using var linked=CancellationTokenSource.CreateLinkedTokenSource(stop,ct);result=await action(linked.Token);});return scope.IsCurrent?result!:Result<T>.Fail("module-unavailable","Расширение отключено.");}
        catch(OperationCanceledException){return Result<T>.Fail("cancelled","Операция отменена.");}
    }
    public ValueTask<Result<DownloadDraft>> PrepareAsync(DownloadRequest request,CancellationToken ct)=>Run(Right.DownloadCreate,c=>service.PrepareAsync(request,c),ct);
    public ValueTask<Result<DownloadPlan>> PlanAsync(Guid draft,IReadOnlyList<string> files,RootRef target,CancellationToken ct)=>Run(Right.DownloadCreate,c=>service.PlanAsync(draft,files,target,c),ct);
    public ValueTask<Result<DownloadPlan>> PreviewAsync(DownloadSelection selection,CancellationToken ct)=>Run(Right.DownloadCreate,c=>service.PreviewAsync(selection,c),ct);
    public ValueTask<Result<Job>> EnqueueAsync(Command command,Guid plan,string digest,CancellationToken ct)=>Run(Right.DownloadCreate,c=>service.EnqueueAsync(command,plan,digest,c),ct);
    public ValueTask<Result<Job>> ControlAsync(Command command,Guid job,string action,CancellationToken ct)=>Run(Right.DownloadControl,c=>service.ControlAsync(command,job,action,c),ct);
    public ValueTask<Result<IReadOnlyList<DownloadEntry>>> ListAsync(CancellationToken ct)=>Run(Right.DownloadControl,c=>service.ListAsync(c),ct);
    public ValueTask<Result<DownloadLimits>> LimitsAsync(DownloadLimits? limits,CancellationToken ct)=>Run(Right.DownloadControl,c=>service.LimitsAsync(limits,c),ct);
    public async IAsyncEnumerable<Job> ObserveAsync([System.Runtime.CompilerServices.EnumeratorCancellation]CancellationToken ct){while(scope.IsCurrent&&!ct.IsCancellationRequested){var result=await ListAsync(ct);if(!result.Success)yield break;foreach(var entry in result.Value!)yield return entry.Job;await Task.Delay(1000,ct);}}
}
