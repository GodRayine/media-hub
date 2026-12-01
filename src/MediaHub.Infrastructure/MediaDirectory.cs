using MediaHub.Application.Contracts;
using MediaHub.Infrastructure.Downloads;
namespace MediaHub.Infrastructure;

// Physical directory, not the future metadata library. No file is moved or renamed.
public sealed class MediaDirectory(string path,DownloadManager downloads) : IMediaDirectory {
    const int MaxFolders=200,MaxEntries=10000,MaxFiles=500,MaxDepth=32;
    static readonly HashSet<string> VideoExtensions=new(StringComparer.OrdinalIgnoreCase){".mp4",".mkv",".avi",".webm",".mov",".m4v",".mpg",".mpeg",".ts",".m2ts",".wmv",".flv",".ogv"};
    readonly string root=Path.GetFullPath(path);
    internal string RootPath=>root;
    internal string FolderPath(string? folder)=>Resolve(folder);
    internal static bool IsVideo(string path)=>VideoExtensions.Contains(Path.GetExtension(path));
    string EnsureRoot(){DownloadPaths.CheckLinks(root);Directory.CreateDirectory(root);DownloadPaths.CheckLinks(root);return root;}
    string Resolve(string? folder){var at=EnsureRoot();if(folder==null)return at;ValidateName(folder);at=DownloadPaths.Safe(at,folder);if(!Directory.Exists(at))throw new DirectoryNotFoundException();return at;}
    void ValidateName(string name){
        if(string.IsNullOrWhiteSpace(name)||name.StartsWith('.')||name.Contains('/')||name.Contains('\\'))throw new ArgumentException("One visible folder name required");
        // Reuse the same portable filename policy as the transfer engine.
        _=DownloadPaths.Safe(root,name);
    }
    static bool Visible(string entry)=>!Path.GetFileName(entry).StartsWith('.')&&(File.GetAttributes(entry)&(FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint))==0;
    static Result<T> Failure<T>(Exception error)=>error switch{
        OperationCanceledException=>Result<T>.Fail("cancelled","Операция отменена."),
        DirectoryNotFoundException=>Result<T>.Fail("not-found","Папка больше не существует. Обновите список."),
        ArgumentException or InvalidDataException=>Result<T>.Fail("invalid-name","Введите одно имя папки без точек в начале, разделителей и служебных символов."),
        _=>Result<T>.Fail("storage-unavailable","Не удалось открыть медиакаталог. Проверьте права доступа к папке программы и повторите попытку.",true)
    };
    public async ValueTask<Result<MediaDirectorySnapshot>> ReadAsync(string? folder,CancellationToken cancellation){
        try{return await Task.Run(()=>{
            cancellation.ThrowIfCancellationRequested();var selected=Resolve(folder);bool truncated=false;int visited=0;
            var folders=new List<MediaFolder>();
            foreach(var entry in Directory.EnumerateDirectories(root)){
                cancellation.ThrowIfCancellationRequested();if(++visited>MaxEntries){truncated=true;break;}
                if(!Visible(entry))continue;if(folders.Count==MaxFolders){truncated=true;break;}folders.Add(new(Path.GetFileName(entry)));
            }
            folders.Sort((a,b)=>StringComparer.OrdinalIgnoreCase.Compare(a.Name,b.Name));
            var files=new List<MediaDirectoryFile>();var pending=new Stack<(string Path,int Depth)>();pending.Push((selected,0));visited=0;
            while(pending.TryPop(out var next)){
                cancellation.ThrowIfCancellationRequested();DownloadPaths.CheckLinks(next.Path);
                foreach(var entry in Directory.EnumerateFileSystemEntries(next.Path)){
                    cancellation.ThrowIfCancellationRequested();if(++visited>MaxEntries){truncated=true;pending.Clear();break;}
                    if(!Visible(entry))continue;
                    if(Directory.Exists(entry)){if(next.Depth<MaxDepth)pending.Push((entry,next.Depth+1));else truncated=true;}
                    else if(VideoExtensions.Contains(Path.GetExtension(entry))){
                        if(files.Count==MaxFiles){truncated=true;pending.Clear();break;}
                        DownloadPaths.CheckLinks(entry);var info=new System.IO.FileInfo(entry);files.Add(new(Path.GetRelativePath(root,entry),info.Length));
                    }
                }
                if(files.Count==MaxFiles&&pending.Count>0){truncated=true;break;}
            }
            files.Sort((a,b)=>StringComparer.OrdinalIgnoreCase.Compare(a.RelativeName,b.RelativeName));
            return Result<MediaDirectorySnapshot>.Ok(new(root,folder,folders,files,truncated));
        },cancellation);}catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or OperationCanceledException){return Failure<MediaDirectorySnapshot>(e);}
    }
    public async ValueTask<Result<MediaFolder>> CreateFolderAsync(string name,CancellationToken cancellation){
        try{return await Task.Run(()=>{cancellation.ThrowIfCancellationRequested();ValidateName(name);var at=DownloadPaths.Safe(EnsureRoot(),name);Directory.CreateDirectory(at);DownloadPaths.CheckLinks(at);return Result<MediaFolder>.Ok(new(name));},cancellation);}
        catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or OperationCanceledException){return Failure<MediaFolder>(e);}
    }
    public async ValueTask<Result<RootInfo>> DownloadTargetAsync(string? folder,CancellationToken cancellation){
        try{cancellation.ThrowIfCancellationRequested();var at=await Task.Run(()=>Resolve(folder),cancellation);cancellation.ThrowIfCancellationRequested();return Result<RootInfo>.Ok(await downloads.RegisterRootAsync(at));}
        catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or OperationCanceledException){return Failure<RootInfo>(e);}
    }
}
