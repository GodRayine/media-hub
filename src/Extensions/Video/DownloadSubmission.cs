using MediaHub.Application.Contracts;
namespace MediaHub.Extensions.Video;

// One user action, still a fresh validated host plan and an explicit commit.
internal static class DownloadSubmission {
    internal static async ValueTask<Result<Job>> SubmitAsync(IDownloadWorkspace downloads,Guid draft,IReadOnlyList<string> files,RootRef root,Command command,CancellationToken ct){
        if(files.Count==0)return Result<Job>.Fail("empty-selection","Выберите хотя бы один файл.");
        var preview=await downloads.PlanAsync(draft,files,root,ct);
        if(!preview.Success)return Result<Job>.Fail(preview.Error!.Code,preview.Error.Message,preview.Error.Retryable);
        var plan=preview.Value!;
        if(plan.Blockers.Count>0)return Result<Job>.Fail("blocked",string.Join("\n",plan.Blockers.Select(b=>b.Message)));
        ct.ThrowIfCancellationRequested();
        return await downloads.EnqueueAsync(command,plan.Id,plan.Digest,ct);
    }
}
