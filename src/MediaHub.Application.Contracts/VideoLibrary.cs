namespace MediaHub.Application.Contracts;

public sealed record VideoMetadata(string Title,int? Season=null,int? Episode=null,int? Year=null,string Description="",string CoverKey="");
public sealed record VideoProgress(long PositionMs,long DurationMs,bool Watched);
public sealed record LibraryVideo(Guid Id,string Version,string FileName,string DisplayPath,string Group,string GroupName,long Bytes,string Sha256,string Availability,VideoMetadata Metadata,bool Manual,int Copies) {
    public string SuggestedRelativeName { get; init; } = "";
    public VideoProgress? Progress { get; init; }
}
public sealed record LibraryGroup(string Key,string Name);
public sealed record FileOperation(Guid Id,string Kind,string State,string Message,bool CanResume,bool CanRestore){public string Name { get; init; } = "";}
public sealed record LibrarySnapshot(IReadOnlyList<LibraryVideo> Videos,IReadOnlyList<LibraryGroup> Groups,IReadOnlyList<FileOperation> Operations,bool Scanning,string Status){public string MediaPath { get; init; } = "";}
public sealed record FileRelocation(string Source,string Destination,long Bytes);
public sealed record OrganizationPlan(Guid Id,string Digest,DateTimeOffset Expires,long Bytes,IReadOnlyList<FileRelocation> Files,IReadOnlyList<Fault> Blockers);
public interface IVideoLibrary {
    ValueTask<Result<LibrarySnapshot>> ReadAsync(CancellationToken cancellation);
    ValueTask<Result<bool>> RefreshAsync(bool verify,CancellationToken cancellation);
    ValueTask<Result<LibraryVideo>> UpdateAsync(Guid video,string version,VideoMetadata metadata,bool automatic,CancellationToken cancellation);
    ValueTask<Result<LibraryVideo>> RelinkAsync(Guid video,string version,Guid selectedFile,CancellationToken cancellation);
    ValueTask<Result<byte[]>> CoverAsync(string key,CancellationToken cancellation);
    ValueTask<Result<OrganizationPlan>> PreviewOrganizationAsync(Guid video,string version,string relativeName,CancellationToken cancellation);
    ValueTask<Result<FileOperation>> CommitOrganizationAsync(Guid plan,string digest,CancellationToken cancellation);
    ValueTask<Result<FileOperation>> ResumeAsync(Guid operation,bool restore,CancellationToken cancellation);
}
