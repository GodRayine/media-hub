using MediaHub.Application.Contracts;
namespace MediaHub.Hosting;
public sealed class ScopedVideoLibrary(IManagedCapabilityScope scope,IVideoLibrary service) : IVideoLibrary {
    async ValueTask<Result<T>> Run<T>(Right right,Func<CancellationToken,ValueTask<Result<T>>> action,CancellationToken ct){
        if(!scope.Allows(new(right,"media")))return Result<T>.Fail("permission-denied","Нет доступа к видеотеке.");Result<T>? result=null;
        try{await scope.RunAsync(async stop=>{using var linked=CancellationTokenSource.CreateLinkedTokenSource(stop,ct);result=await action(linked.Token);});return scope.IsCurrent?result!:Result<T>.Fail("module-unavailable","Расширение отключено.");}catch(OperationCanceledException){return Result<T>.Fail("cancelled","Действие отменено.");}
    }
    public ValueTask<Result<LibrarySnapshot>> ReadAsync(CancellationToken ct)=>Run(Right.LibraryRead,c=>service.ReadAsync(c),ct);
    public ValueTask<Result<bool>> RefreshAsync(bool verify,CancellationToken ct)=>Run(Right.LibraryRead,c=>service.RefreshAsync(verify,c),ct);
    public ValueTask<Result<LibraryVideo>> UpdateAsync(Guid id,string version,VideoMetadata metadata,bool auto,CancellationToken ct)=>Run(Right.LibraryWrite,c=>service.UpdateAsync(id,version,metadata,auto,c),ct);
    public ValueTask<Result<LibraryVideo>> RelinkAsync(Guid id,string version,Guid selectedFile,CancellationToken ct)=>Run(Right.LibraryWrite,c=>service.RelinkAsync(id,version,selectedFile,c),ct);
    public ValueTask<Result<byte[]>> CoverAsync(string key,CancellationToken ct)=>Run(Right.LibraryRead,c=>service.CoverAsync(key,c),ct);
    public ValueTask<Result<OrganizationPlan>> PreviewOrganizationAsync(Guid id,string version,string relative,CancellationToken ct)=>Run(Right.FilePlan,c=>service.PreviewOrganizationAsync(id,version,relative,c),ct);
    public ValueTask<Result<FileOperation>> CommitOrganizationAsync(Guid plan,string digest,CancellationToken ct)=>Run(Right.FileCommit,c=>service.CommitOrganizationAsync(plan,digest,c),ct);
    public ValueTask<Result<FileOperation>> ResumeAsync(Guid operation,bool restore,CancellationToken ct)=>Run(Right.FileCommit,c=>service.ResumeAsync(operation,restore,c),ct);
}
