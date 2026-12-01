using System.Text.Json;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure.Downloads;
namespace MediaHub.Infrastructure;

internal sealed record PlaybackFile(Guid Video,string Path,string Hash,string Title);
internal sealed record PlaybackBookmark(string Hash,long PositionMs,long DurationMs,bool Completed);
public sealed partial class VideoLibrary {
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
        var json=await profile.ReadAsync("playback",video.ToString("N"),ct);if(json==null)return null;
        PlaybackBookmark? value;try{value=JsonSerializer.Deserialize<PlaybackBookmark>(json);}catch(JsonException){return null;}
        return value is {PositionMs:>=0,DurationMs:>0}&&value.PositionMs<=value.DurationMs&&value.Hash==hash?value:null;
    }
    public Task SaveAsync(Guid video,PlaybackBookmark value,CancellationToken ct=default){
        if(value.Hash.Length!=64||!value.Hash.All(Uri.IsHexDigit)||value.PositionMs<0||value.DurationMs<=0||value.PositionMs>value.DurationMs)throw new ArgumentException("Invalid playback position");
        return profile.WriteAsync("playback",video.ToString("N"),JsonSerializer.Serialize(value),ct);
    }
}
