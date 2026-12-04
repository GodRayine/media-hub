using System.Text.Json;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure.Downloads;
namespace MediaHub.Infrastructure;

internal sealed record PlaybackFile(Guid Video,string Path,string Hash,string Title);
internal sealed record PlaybackBookmark(string Hash,long PositionMs,long DurationMs,bool Completed);
public sealed partial class SqliteProfile {
    internal Task<Dictionary<string,string>> ReadPlaybackAsync(CancellationToken ct)=>Submit(()=>{
        using var command=db.CreateCommand();command.CommandText="SELECT key,json FROM settings WHERE owner IN ('playback','sync.playback') ORDER BY CASE owner WHEN 'playback' THEN 0 ELSE 1 END";
        using var reader=command.ExecuteReader();var result=new Dictionary<string,string>();while(reader.Read())result[reader.GetString(0)]=reader.GetString(1);return result;
    },ct);
}
public sealed partial class VideoLibrary {
    internal async ValueTask<Result<bool>> SetWatchStateAsync(Guid id,string version,bool watched,bool reset,CancellationToken ct){
        await gate.WaitAsync(ct);try{
            var row=state.Rows.FirstOrDefault(r=>r.Id==id);
            if(row==null||Version(row)!=version)return Result<bool>.Fail("conflict","Сведения изменились. Обновите выбранное видео.");
            var store=new PlaybackBookmarks(profile);var old=await store.ReadAsync(id,row.Hash,ct);
            if(old==null)return Result<bool>.Fail("unknown-duration","Сначала откройте видео, чтобы определить длительность.");
            await store.SaveAsync(id,new(row.Hash,reset?0:watched?old.DurationMs:old.PositionMs,old.DurationMs,watched),ct);return Result<bool>.Ok(true);
        }finally{gate.Release();}
    }
    // Same series identity and catalog group only; duplicates/missing episodes are skipped.
    internal async Task<LibraryVideo?> NextPlaybackAsync(Guid video,CancellationToken ct){
        await gate.WaitAsync(ct);try{
            var current=state.Rows.SingleOrDefault(r=>r.Id==video);if(current?.Metadata.Episode==null)return null;
            var m=current.Metadata;int season=m.Season??1;
            var next=state.Rows.Where(r=>r.Id!=video&&r.Availability=="available"&&r.Hash!=current.Hash&&r.Group==current.Group&&r.Metadata.Title.Equals(m.Title,StringComparison.OrdinalIgnoreCase)&&r.Metadata.Year==m.Year&&r.Metadata.Episode.HasValue&&((r.Metadata.Season??1)>season||(r.Metadata.Season??1)==season&&r.Metadata.Episode>m.Episode)).OrderBy(r=>r.Metadata.Season??1).ThenBy(r=>r.Metadata.Episode).ThenBy(r=>r.Path,StringComparer.OrdinalIgnoreCase).FirstOrDefault();
            return next==null?null:Public(next,1);
        }finally{gate.Release();}
    }
    internal async Task<Result<string>> PrepareSubtitleAsync(string path,CancellationToken ct){
        try{
            path=Path.GetFullPath(path);DownloadPaths.CheckLinks(path);
            var extension=Path.GetExtension(path).ToLowerInvariant();if(!new[]{".srt",".ass",".ssa",".vtt",".sub"}.Contains(extension)||!Visible(path)||new System.IO.FileInfo(path).Length is <1 or >10485760)throw new InvalidDataException();
            var bytes=await File.ReadAllBytesAsync(path,ct);if(bytes.Length>10485760)throw new InvalidDataException();
            var root=Path.Combine(profile.DirectoryPath,"subtitles");DownloadPaths.CheckLinks(root);Directory.CreateDirectory(root);
            var target=Path.Combine(root,Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))+extension);
            if(!File.Exists(target)){var temporary=target+"."+Guid.NewGuid().ToString("N")+".tmp";try{await File.WriteAllBytesAsync(temporary,bytes,ct);try{File.Move(temporary,target,false);}catch(IOException)when(File.Exists(target)){} }finally{if(File.Exists(temporary))File.Delete(temporary);}}
            return Result<string>.Ok(target);
        }catch(Exception e)when(e is not OutOfMemoryException){return Fail<string>(e);}
    }
    // Host-only resolver. Extensions supply catalog identity, never an arbitrary path/URL.
    internal async Task<Result<PlaybackFile>> ResolvePlaybackAsync(Guid video,CancellationToken ct){
        try{
            Row? row;await gate.WaitAsync(ct);try{row=state.Rows.SingleOrDefault(r=>r.Id==video);}finally{gate.Release();}
            if(row==null||row.Availability!="available")return Result<PlaybackFile>.Fail("missing-file","Видео недоступно. Найдите файл в сведениях о видео.");
            DownloadPaths.CheckLinks(row.Path);
            if(!Visible(row.Path)||await HashAsync(row.Path,ct)!=row.Hash)return Result<PlaybackFile>.Fail("changed-file","Файл изменился. Проверьте файлы в медиатеке и откройте видео заново.");
            return Result<PlaybackFile>.Ok(new(video,row.Path,row.Hash,row.Metadata.Title));
        }catch(Exception e)when(e is not OutOfMemoryException){return Fail<PlaybackFile>(e);}
    }
}
internal sealed class PlaybackBookmarks(SqliteProfile profile){
    public async Task<PlaybackBookmark?> ReadAsync(Guid video,string hash,CancellationToken ct){
        var json=await profile.ReadAsync("sync.playback",hash,ct)??await profile.ReadAsync("playback",video.ToString("N"),ct);if(json==null)return null;
        return Parse(json,hash);
    }
    internal static PlaybackBookmark? Parse(string? json,string hash){
        if(json==null)return null;PlaybackBookmark? value;try{value=JsonSerializer.Deserialize<PlaybackBookmark>(json);}catch(JsonException){return null;}
        return value is {PositionMs:>=0,DurationMs:>0}&&value.PositionMs<=value.DurationMs&&value.Hash==hash?value:null;
    }
    public Task SaveAsync(Guid video,PlaybackBookmark value,CancellationToken ct=default){
        if(value.Hash.Length!=64||!value.Hash.All(Uri.IsHexDigit)||value.PositionMs<0||value.DurationMs<=0||value.PositionMs>value.DurationMs)throw new ArgumentException("Invalid playback position");
        return profile.WriteAsync("playback",video.ToString("N"),JsonSerializer.Serialize(value),ct);
    }
}
