namespace MediaHub.Application.Contracts;

// Optional service API1.3. Paths and transport URLs remain inside the host.
public sealed record DownloadRequest(ReleaseRef? Release=null,string? OptionId=null,string? Address=null);
public sealed record DownloadFile(string Id,string Name,long Bytes);
public sealed record DownloadDraft(Guid Id,string Title,IReadOnlyList<DownloadFile> Files);
public sealed record DownloadEntry(Job Job,string Title,string Destination,IReadOnlyList<DownloadFile> Files);
public sealed record DownloadLimits(int Active=1,int DownloadKiB=0,int UploadKiB=128);
public interface IDownloadWorkspace : IDownloads {
    ValueTask<Result<DownloadDraft>> PrepareAsync(DownloadRequest request,CancellationToken cancellation);
    ValueTask<Result<DownloadPlan>> PlanAsync(Guid draft,IReadOnlyList<string> files,RootRef target,CancellationToken cancellation);
    ValueTask<Result<IReadOnlyList<DownloadEntry>>> ListAsync(CancellationToken cancellation);
    ValueTask<Result<DownloadLimits>> LimitsAsync(DownloadLimits? limits,CancellationToken cancellation);
}
