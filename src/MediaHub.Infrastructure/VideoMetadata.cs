using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure.Downloads;
namespace MediaHub.Infrastructure;
public sealed partial class VideoLibrary {
    static Match Match(string value,string pattern)=>Regex.Match(value,pattern,RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(100));
    internal static VideoMetadata Guess(string path,string group){
        var stem=Path.GetFileNameWithoutExtension(path);var numbered=Match(stem.Replace('_',' ').Replace('.',' '),@"^(.*?)\bS(\d{1,3})[ ._-]*E(\d{1,4})(?:\b|[._ -])");if(!numbered.Success)numbered=Match(stem,@"^(.*?)(\d{1,3})x(\d{1,4})(?:\b|[._ -])");
        int? season=null,episode=null,year=null;string title=stem;
        if(numbered.Success){title=numbered.Groups[1].Value;season=int.Parse(numbered.Groups[2].Value);episode=int.Parse(numbered.Groups[3].Value);}
        var parent=Path.GetDirectoryName(path)!;var seasonFolder=Match(Path.GetFileName(parent),@"^(?:(?:season|сезон)[ ._-]*|S)(\d{1,3})$");
        if(seasonFolder.Success){season??=int.Parse(seasonFolder.Groups[1].Value);var ep=Match(stem,@"^(?:E|episode|серия)?[ ._-]*(\d{1,4})(?:$|[ ._-])");if(ep.Success){episode??=int.Parse(ep.Groups[1].Value);title=(Path.GetFileName(Path.GetDirectoryName(parent))??group);}}
        if(episode==null){var only=Match(stem.Replace('_',' ').Replace('.',' '),@"^(.*?)\bE(?:pisode)?[ -]*(\d{1,4})\b");if(only.Success){title=only.Groups[1].Value;season??=1;episode=int.Parse(only.Groups[2].Value);}else if(Match(stem,@"^\d{1,3}$").Success&&group!="Media"){episode=int.Parse(stem);season??=1;title=seasonFolder.Success?(Path.GetFileName(Path.GetDirectoryName(parent))??group):group;}}
        if(episode==null){var anime=Match(stem.Replace('_',' ').Replace('.',' '),@"^(.+?)\s+-\s+(\d{1,3})(?:$|\s)");if(anime.Success){title=anime.Groups[1].Value;season??=1;episode=int.Parse(anime.Groups[2].Value);}}
        if(string.IsNullOrWhiteSpace(title)||title.Trim(' ','.','_','-').Length==0)title=seasonFolder.Success?(Path.GetFileName(Path.GetDirectoryName(parent))??group):Path.GetFileName(parent).StartsWith("MediaHub-",StringComparison.OrdinalIgnoreCase)?group:Path.GetFileName(parent);
        var date=Match(title,@"(?:\(|\b)((?:19|20)\d{2})(?:\)|\b)");if(date.Success){year=int.Parse(date.Groups[1].Value);title=title.Remove(date.Index,date.Length);}
        title=Regex.Replace(title,@"(?i)[ ._-]+(?:\[?\d{3,4}p|WEB[ .-]?DL|BDRip|BluRay|HEVC|x26[45])\b.*","");
        title=Regex.Replace(title.Replace('_',' ').Replace('.',' '),@"\s+"," ").Trim(' ','-');if(title.Length==0)title=group.Length>0?group:stem;
        return new(title,season,episode,year);
    }
    string CoverPath(string key){if(!Regex.IsMatch(key,@"^[A-F0-9]{64}$",RegexOptions.CultureInvariant))throw new ArgumentException("Invalid cover");var root=Path.Combine(profile.DirectoryPath,"covers");DownloadPaths.CheckLinks(root);return DownloadPaths.Safe(root,key+".image");}
    internal static bool CoverHeader(byte[] bytes){
        if(bytes.Length<24||bytes.Length>20*1024*1024)return false;
        if(bytes.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})){long w=BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16,4)),h=BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20,4));return w>0&&h>0&&w*h<=16000000;}
        if(bytes[0]!=255||bytes[1]!=216)return false;
        int at=2;while(at+4<bytes.Length){if(bytes[at++]!=255)return false;byte marker=bytes[at++];if(marker is 216 or 217)continue;int len=BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(at,2));if(len<2||at+len>bytes.Length)return false;if(marker is 192 or 193 or 194){if(len<7)return false;long h=BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(at+3,2)),w=BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(at+5,2));return w>0&&h>0&&w*h<=16000000;}at+=len;}return false;
    }
    internal async Task<string> StoreCoverAsync(string path,CancellationToken ct){
        DownloadPaths.CheckLinks(path);if(new System.IO.FileInfo(path).Length>20*1024*1024)throw new InvalidDataException("Cover too large");var bytes=await File.ReadAllBytesAsync(path,ct);if(!CoverHeader(bytes)||ValidateCover!=null&&!ValidateCover(path))throw new InvalidDataException("Invalid cover image");
        var key=Convert.ToHexString(SHA256.HashData(bytes));var target=CoverPath(key);Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        if(!File.Exists(target)){var temporary=target+"."+Guid.NewGuid().ToString("N")+".tmp";try{await File.WriteAllBytesAsync(temporary,bytes,ct);try{File.Move(temporary,target,false);}catch(IOException)when(File.Exists(target)){} }finally{if(File.Exists(temporary))File.Delete(temporary);}}
        return key;
    }
    readonly Dictionary<string,(long Bytes,long Modified,string Key)> coverCache=new(StringComparer.OrdinalIgnoreCase);
    async Task<string> AutoCoverAsync(string video,CancellationToken ct){
        var parent=Path.GetDirectoryName(video)!;var candidates=new List<string>();foreach(var ext in new[]{".jpg",".png",".jpeg"})candidates.Add(Path.Combine(parent,Path.GetFileNameWithoutExtension(video)+ext));
        for(int level=0;level<2&&!string.IsNullOrEmpty(parent);level++,parent=Path.GetDirectoryName(parent)??"")foreach(var name in new[]{"cover","poster","folder"})foreach(var ext in new[]{".jpg",".png",".jpeg"})candidates.Add(Path.Combine(parent,name+ext));
        foreach(var path in candidates.Where(File.Exists))try{var info=new System.IO.FileInfo(path);if(coverCache.TryGetValue(path,out var old)&&old.Bytes==info.Length&&old.Modified==info.LastWriteTimeUtc.Ticks)return old.Key;var key=await StoreCoverAsync(path,ct);coverCache[path]=(info.Length,info.LastWriteTimeUtc.Ticks,key);return key;}catch(Exception e)when(e is IOException or InvalidDataException or UnauthorizedAccessException){}return "";
    }
    public async ValueTask<Result<byte[]>> CoverAsync(string key,CancellationToken cancellation){try{var path=CoverPath(key);if(new System.IO.FileInfo(path).Length>20*1024*1024)throw new InvalidDataException();return Result<byte[]>.Ok(await File.ReadAllBytesAsync(path,cancellation));}catch(Exception e)when(e is not OutOfMemoryException){return Fail<byte[]>(e);}}
    internal async ValueTask<Result<LibraryVideo>> ChooseCoverAsync(Guid video,string version,string path,CancellationToken ct){try{var key=await StoreCoverAsync(path,ct);Row? row;await gate.WaitAsync(ct);try{row=state.Rows.SingleOrDefault(r=>r.Id==video);}finally{gate.Release();}return row==null?Result<LibraryVideo>.Fail("not-found","Видео не найдено."):await UpdateAsync(video,version,row.Metadata with{CoverKey=key},false,ct);}catch(Exception e)when(e is not OutOfMemoryException){return Fail<LibraryVideo>(e);}}
}
