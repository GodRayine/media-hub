namespace MediaHub.Application.Contracts;

// Optional service API1.5. Names are relative to the host-owned media directory.
public sealed record MediaFolder(string Name);
public sealed record MediaDirectoryFile(string RelativeName,long Bytes);
public sealed record MediaDirectorySnapshot(string DisplayPath,string? Folder,IReadOnlyList<MediaFolder> Folders,IReadOnlyList<MediaDirectoryFile> Files,bool Truncated);
public interface IMediaDirectory {
    ValueTask<Result<MediaDirectorySnapshot>> ReadAsync(string? folder,CancellationToken cancellation);
    ValueTask<Result<MediaFolder>> CreateFolderAsync(string name,CancellationToken cancellation);
    ValueTask<Result<RootInfo>> DownloadTargetAsync(string? folder,CancellationToken cancellation);
}
