namespace MediaHub.Application.Contracts;

// Optional service API1.6. Source capabilities are minted only by a host picker.
public sealed record ImportSource(Guid Id,string Name,bool IsDirectory);
public sealed record ImportFile(string RelativeName,long Bytes,string Sha256,bool Identical);
public sealed record ImportPlan(Guid Id,string Digest,DateTimeOffset Expires,string Destination,long Bytes,IReadOnlyList<ImportFile> Files,IReadOnlyList<Fault> Blockers);
public sealed record ImportReceipt(Guid Plan,string Destination,int Added,int Skipped,long Bytes);
public sealed record ImportProgress(string State,long CopiedBytes,long TotalBytes,int CopiedFiles,int TotalFiles);
public interface ILocalMediaImport {
    ValueTask<Result<ImportPlan>> PreviewAsync(Guid source,string? folder,string name,CancellationToken cancellation);
    ValueTask<Result<ImportReceipt>> CommitAsync(Guid plan,string digest,CancellationToken cancellation);
    ValueTask<Result<ImportProgress>> ProgressAsync(Guid plan,CancellationToken cancellation);
}
