using MediaHub.Application.Contracts;
namespace MediaHub.Hosting;

public sealed class ScopedDocuments(IManagedCapabilityScope scope,IDocumentWorkspace service) : IDocumentWorkspace {
    async ValueTask<Result<T>> Run<T>(Right right,Func<CancellationToken,ValueTask<Result<T>>> work,CancellationToken ct){
        if(!scope.Allows(new(right,"documents")))return Result<T>.Fail("permission-denied","Нет доступа к документам.");
        Result<T>? result=null;
        try{await scope.RunAsync(async stop=>{using var linked=CancellationTokenSource.CreateLinkedTokenSource(stop,ct);result=await work(linked.Token);});return scope.IsCurrent?result!:Result<T>.Fail("module-unavailable","Расширение отключено.");}
        catch(OperationCanceledException){return Result<T>.Fail("cancelled","Действие отменено.");}
    }
    public ValueTask<Result<IReadOnlyList<DocumentInfo>>> ListAsync(CancellationToken ct)=>Run(Right.DocumentRead,c=>service.ListAsync(c),ct);
    public ValueTask<Result<DocumentInfo>> GetAsync(Guid id,CancellationToken ct)=>Run(Right.DocumentRead,c=>service.GetAsync(id,c),ct);
    public ValueTask<Result<DocumentInfo>> ImportAsync(Guid id,string digest,CancellationToken ct)=>Run(Right.DocumentWrite,c=>service.ImportAsync(id,digest,c),ct);
    public ValueTask<Result<ReaderPage>> ReadAsync(Guid id,Guid revision,int section,int width,string? password,CancellationToken ct)=>Run(Right.DocumentRead,c=>service.ReadAsync(id,revision,section,width,password,c),ct);
    public ValueTask<Result<byte[]>> ImageAsync(Guid id,Guid revision,string image,CancellationToken ct)=>Run(Right.DocumentRead,c=>service.ImageAsync(id,revision,image,c),ct);
    public ValueTask<Result<IReadOnlyList<ReaderSearchHit>>> SearchAsync(Guid id,Guid revision,string text,string? password,CancellationToken ct)=>Run(Right.DocumentRead,c=>service.SearchAsync(id,revision,text,password,c),ct);
    public ValueTask<Result<DocumentInfo>> SavePdfAsync(Command command,Guid id,Guid revision,IReadOnlyList<PdfMutation> mutations,bool branch,string? password,CancellationToken ct)=>Run(Right.DocumentWrite,c=>service.SavePdfAsync(command,id,revision,mutations,branch,password,c),ct);
    public ValueTask<Result<DocumentInfo>> PreferAsync(Guid id,string version,Guid revision,bool resolve,CancellationToken ct)=>Run(Right.DocumentWrite,c=>service.PreferAsync(id,version,revision,resolve,c),ct);
    public ValueTask<Result<bool>> PositionAsync(Guid id,ReadingPosition position,CancellationToken ct)=>Run(Right.DocumentWrite,c=>service.PositionAsync(id,position,c),ct);
    public ValueTask<Result<DocumentInfo>> BookmarkAsync(Guid id,string version,ReadingBookmark bookmark,bool remove,CancellationToken ct)=>Run(Right.DocumentWrite,c=>service.BookmarkAsync(id,version,bookmark,remove,c),ct);
    public ValueTask<Result<bool>> ExportAsync(Guid id,Guid revision,Stream target,CancellationToken ct)=>Run(Right.DocumentRead,c=>service.ExportAsync(id,revision,target,c),ct);
}
