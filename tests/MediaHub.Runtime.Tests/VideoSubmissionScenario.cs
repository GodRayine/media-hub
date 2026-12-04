using MediaHub.Application.Contracts;
using MediaHub.Extensions.Video;
using System.Text.Json;

static class VideoSubmissionScenario {
    public static async Task Run(string path){
        if(Directory.Exists(path))throw new InvalidOperationException("Fresh QA output required");Directory.CreateDirectory(path);
        var host=new Host();var draft=Guid.NewGuid();var root=new RootRef(Guid.NewGuid());var command=new Command(Guid.NewGuid(),"");string[] files=["selected-video"];
        int checks=0;void Check(bool ok,string message){checks++;if(!ok)throw new InvalidOperationException(message);}
        async Task<Result<Job>> Submit(IReadOnlyList<string>? chosen=null,CancellationToken ct=default)=>await DownloadSubmission.SubmitAsync(host,draft,chosen??files,root,command,ct);
        Check(!(await Submit([])).Success&&host.Plans==0&&host.Commits==0,"Empty selection must not plan or enqueue");
        host.Mode="error";Check((await Submit()).Error?.Code=="stale-source"&&host.Commits==0,"Host plan error preserves failure without commit");
        host.Mode="blocked";Check((await Submit()).Error?.Message=="No space"&&host.Commits==0,"Blockers remain visible and prevent commit");
        using var cancel=new CancellationTokenSource();host.Mode="cancel";host.Cancel=cancel;bool stopped=false;
        try{await Submit(ct:cancel.Token);}catch(OperationCanceledException){stopped=true;}
        Check(stopped&&host.Commits==0,"Cancellation between validation and commit must stop enqueue");
        host.Mode="ok";var result=await Submit();Check(result.Success&&host.Commits==1,"Explicit retry commits exactly once");
        Check(host.LastDraft==draft&&host.LastRoot==root&&host.LastFiles.SequenceEqual(files),"Only selected files and destination reach host");
        Check(host.LastCommand==command&&host.CommitId==host.Plan.Id&&host.CommitDigest==host.Plan.Digest,"Fresh plan identity/digest and idempotent command reach enqueue unchanged");
        await File.WriteAllTextAsync(Path.Combine(path,"result.json"),JsonSerializer.Serialize(new{scenario="A03",variant="video-submit-technical",passed=true,assertions=checks,plans=host.Plans,commits=host.Commits,scope="UI orchestration only; fake port, no network"},new JsonSerializerOptions{WriteIndented=true}));
        Console.WriteLine("A03 video submission PASS");
    }
    sealed class Host:IDownloadWorkspace {
        internal string Mode="";internal int Plans,Commits;internal CancellationTokenSource? Cancel;internal Guid LastDraft,CommitId;internal RootRef LastRoot=new(Guid.Empty);internal string[] LastFiles=[];internal Command? LastCommand;internal string CommitDigest="";
        internal DownloadPlan Plan=new(Guid.NewGuid(),"fresh-host-digest",DateTimeOffset.UtcNow.AddMinutes(1),42,[]);
        public ValueTask<Result<DownloadPlan>> PlanAsync(Guid draft,IReadOnlyList<string> files,RootRef root,CancellationToken ct){Plans++;LastDraft=draft;LastRoot=root;LastFiles=files.ToArray();if(Mode=="cancel")Cancel!.Cancel();return ValueTask.FromResult(Mode=="error"?Result<DownloadPlan>.Fail("stale-source","Source changed"):Result<DownloadPlan>.Ok(Mode=="blocked"?Plan with{Blockers=[new("space","No space",false)]}:Plan));}
        public ValueTask<Result<Job>> EnqueueAsync(Command command,Guid planId,string digest,CancellationToken ct){Commits++;LastCommand=command;CommitId=planId;CommitDigest=digest;return ValueTask.FromResult(Result<Job>.Ok(new(Guid.NewGuid(),"1",JobState.Queued,0,42,null)));}
        public ValueTask<Result<DownloadDraft>> PrepareAsync(DownloadRequest request,CancellationToken ct)=>throw new NotSupportedException();
        public ValueTask<Result<DownloadPlan>> PreviewAsync(DownloadSelection selection,CancellationToken ct)=>throw new NotSupportedException();
        public ValueTask<Result<IReadOnlyList<DownloadEntry>>> ListAsync(CancellationToken ct)=>throw new NotSupportedException();
        public ValueTask<Result<DownloadLimits>> LimitsAsync(DownloadLimits? limits,CancellationToken ct)=>throw new NotSupportedException();
        public ValueTask<Result<Job>> ControlAsync(Command command,Guid id,string action,CancellationToken ct)=>throw new NotSupportedException();
        public IAsyncEnumerable<Job> ObserveAsync(CancellationToken ct)=>throw new NotSupportedException();
    }
}
