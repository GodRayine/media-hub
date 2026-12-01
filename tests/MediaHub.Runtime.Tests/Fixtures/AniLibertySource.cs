using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MediaHub.Application.Contracts;

namespace MediaHub.Infrastructure.Sources;

/// <summary>Public AniLiberty metadata only. Never fetches HLS/media/torrent bodies.</summary>
public sealed class AniLibertySource : ISourceProvider,ISourceDetails,IDisposable {
    public const string SourceId="aniliberty";
    const string Origin="https://aniliberty.top/api/v1/";
    const int MaxBody=8*1024*1024;
    readonly HttpClient client;
    readonly SemaphoreSlim requests=new(2);
    readonly TimeSpan timeout;
    int disposed;

    public AniLibertySource():this(new SocketsHttpHandler{
        AllowAutoRedirect=false,UseCookies=false,AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate,
        ConnectTimeout=TimeSpan.FromSeconds(10),PooledConnectionLifetime=TimeSpan.FromMinutes(5)
    },TimeSpan.FromSeconds(15)){}
    // Test transport is deliberately internal; production endpoints are fixed.
    internal AniLibertySource(HttpMessageHandler transport,TimeSpan? timeout=null){
        this.timeout=timeout??TimeSpan.FromSeconds(15);
        if(this.timeout<=TimeSpan.Zero||this.timeout>TimeSpan.FromMinutes(1))throw new ArgumentOutOfRangeException(nameof(timeout));
        client=new(transport,true){Timeout=Timeout.InfiniteTimeSpan};
    }
    public void Dispose(){if(Interlocked.Exchange(ref disposed,1)==0)client.Dispose();}

    public async ValueTask<Result<Page<SearchItem>>> SearchAsync(SourceQuery query,CancellationToken cancellation){
        if(query is null||query.Text is null||query.Text.Length>256||query.Text.Any(char.IsControl)||query.Limit is <1 or >50||!Cursor(query.Cursor,out var page))
            return Result<Page<SearchItem>>.Fail("invalid-input","Проверьте поисковый запрос и номер страницы.",field:"query");
        var path=$"anime/catalog/releases?page={page}&limit={query.Limit}";
        if(!string.IsNullOrWhiteSpace(query.Text))path+="&f%5Bsearch%5D="+Uri.EscapeDataString(query.Text.Trim());
        return await ReadAsync(path,root=>{
            var data=Array(root,"data",query.Limit);
            var pagination=root.GetProperty("meta").GetProperty("pagination");
            var current=Long(pagination,"current_page");var total=Long(pagination,"total_pages");
            if(current!=page||total<0||total>1_000_000)throw new InvalidDataException();
            var ids=new HashSet<string>(StringComparer.Ordinal);
            var items=data.Select(item=>{
                var id=Id(item);if(!ids.Add(id))throw new InvalidDataException();
                return new SearchItem(new(SourceId,id,SummaryVersion(item)),Title(item),OptionalText(item,"description",32768));
            }).ToArray();
            return new Page<SearchItem>(System.Array.AsReadOnly(items),page<total?(page+1).ToString(CultureInfo.InvariantCulture):null);
        },cancellation);
    }
    public async ValueTask<Result<SourceReleaseDetails>> GetReleaseAsync(ReleaseRef release,CancellationToken cancellation){
        if(!ValidReference(release))return Result<SourceReleaseDetails>.Fail("invalid-input","Некорректный идентификатор релиза.",field:"release");
        var result=await ReadAsync("anime/releases/"+release.ExternalId,root=>Details(root,release.ExternalId),cancellation);
        if(!result.Success)return Result<SourceReleaseDetails>.Fail(result.Error!.Code,result.Error.Message,result.Error.Retryable,result.Error.Field);
        var snapshot=result.Value!;
        if(release.Version.Length>0&&release.Version!=snapshot.SummaryVersion&&release.Version!=snapshot.Details.Release.Version)
            return Result<SourceReleaseDetails>.Fail("stale-plan","Данные релиза изменились. Откройте его заново.");
        return Result<SourceReleaseDetails>.Ok(snapshot.Details);
    }
    public async ValueTask<Result<IReadOnlyList<DownloadOption>>> OptionsAsync(ReleaseRef release,CancellationToken cancellation){
        if(!ValidReference(release)||!release.Version.StartsWith("sha256:",StringComparison.Ordinal))
            return Result<IReadOnlyList<DownloadOption>>.Fail("invalid-input","Сначала откройте карточку релиза.",field:"release");
        var result=await GetReleaseAsync(release,cancellation);
        if(!result.Success)return Result<IReadOnlyList<DownloadOption>>.Fail(result.Error!.Code,result.Error.Message,result.Error.Retryable,result.Error.Field);
        if(result.Value!.Availability is {} fault)return new(null,fault);
        return Result<IReadOnlyList<DownloadOption>>.Ok(result.Value.Options);
    }
    sealed record Snapshot(SourceReleaseDetails Details,string SummaryVersion);
    static Snapshot Details(JsonElement root,string expectedId){
        var id=Id(root);if(id!=expectedId)throw new InvalidDataException();
        var title=Title(root);var description=OptionalText(root,"description",32768);
        int? year=null;if(root.TryGetProperty("year",out var y)&&y.ValueKind!=JsonValueKind.Null){year=y.GetInt32();if(year is <1900 or >9999)throw new InvalidDataException();}
        var restricted=root.GetProperty("is_blocked_by_geo").GetBoolean()||root.GetProperty("is_blocked_by_copyrights").GetBoolean();
        var episodeIds=new HashSet<string>(StringComparer.Ordinal);
        var episodes=Array(root,"episodes",4096).Select(ep=>{
            var key=Text(ep,"id",128);if(key.Any(char.IsControl)||!episodeIds.Add(key))throw new InvalidDataException();
            var number=ep.GetProperty("ordinal").GetDecimal();if(number<0||number>1_000_000)throw new InvalidDataException();
            return new SourceEpisode(key,number,OptionalText(ep,"name",1024));
        }).OrderBy(ep=>ep.Number).ThenBy(ep=>ep.ExternalId,StringComparer.Ordinal).ToArray();
        var torrentIds=new HashSet<string>(StringComparer.Ordinal);
        var torrents=Array(root,"torrents",128).Select(t=>{
            var key=Id(t);if(!torrentIds.Add(key))throw new InvalidDataException();
            var hash=Text(t,"hash",40).ToLowerInvariant();if(hash.Length!=40||!hash.All(Uri.IsHexDigit))throw new InvalidDataException();
            var bytes=Long(t,"size");if(bytes<=0)throw new InvalidDataException();
            var quality=Text(t.GetProperty("quality"),"value",64);
            var codec=Text(t.GetProperty("codec"),"value",64);
            var range=OptionalText(t,"description",512);
            return new {Id="torrent:"+key,Hash=hash,Bytes=bytes,Label=quality+" · "+codec+(string.IsNullOrWhiteSpace(range)?"":" · "+range)};
        }).OrderBy(t=>t.Id,StringComparer.Ordinal).ToArray();
        // URLs, HLS query tokens, tracker lists, seeders and transient counters
        // never enter a public DTO, manifest version, log or download instruction.
        var canonical=JsonSerializer.SerializeToUtf8Bytes(new{id,title,description,year,restricted,episodes,torrents});
        var version="sha256:"+Convert.ToHexStringLower(SHA256.HashData(canonical));
        var options=restricted?[]:torrents.Select(t=>new DownloadOption(t.Id,t.Label,t.Bytes,System.Array.Empty<string>())).ToArray();
        var availability=restricted?new Fault("permission-denied","Источник ограничил доступ к загрузкам этого релиза.",false):null;
        return new(new(new(SourceId,id,version),title,description,year,System.Array.AsReadOnly(episodes),System.Array.AsReadOnly(options),availability),SummaryVersion(root));
    }

    async ValueTask<Result<T>> ReadAsync<T>(string relative,Func<JsonElement,T> parse,CancellationToken cancellation){
        var entered=false;
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancellation);deadline.CancelAfter(timeout);
        try{
            if(Volatile.Read(ref disposed)!=0)return Result<T>.Fail("module-unavailable","Источник отключён.");
            await requests.WaitAsync(deadline.Token);entered=true;
            using var request=new HttpRequestMessage(HttpMethod.Get,new Uri(Origin+relative));
            request.Headers.Accept.ParseAdd("application/json");request.Headers.UserAgent.ParseAdd("MediaHub/2026.4.9.23");
            using var response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,deadline.Token);
            var status=(int)response.StatusCode;
            if(status!=200){
                var code=status switch{401 or 403=>"permission-denied",404=>"not-found",400 or 422=>"invalid-input",429=>"quota-exceeded",>=300 and <400=>"permission-denied",_=>"network-unavailable"};
                return Result<T>.Fail(code,status is >=300 and <400?"Источник перенаправил запрос. Автоматический переход отключён.":"Не удалось получить данные источника.",status==429||status>=500);
            }
            var media=response.Content.Headers.ContentType?.MediaType;
            if(media is not "application/json"||response.Content.Headers.ContentLength>MaxBody)throw new InvalidDataException();
            await using var stream=await response.Content.ReadAsStreamAsync(deadline.Token);
            using var buffer=new MemoryStream();var chunk=new byte[16384];int count;
            while((count=await stream.ReadAsync(chunk,deadline.Token))>0){if(buffer.Length+count>MaxBody)throw new InvalidDataException();buffer.Write(chunk,0,count);}
            using var json=JsonDocument.Parse(buffer.GetBuffer().AsMemory(0,(int)buffer.Length),new JsonDocumentOptions{MaxDepth=48});
            RejectDuplicateProperties(json.RootElement);
            deadline.Token.ThrowIfCancellationRequested();
            return Result<T>.Ok(parse(json.RootElement));
        }catch(OperationCanceledException){return Result<T>.Fail(Volatile.Read(ref disposed)!=0?"module-unavailable":cancellation.IsCancellationRequested?"cancelled":"timeout","Запрос источника отменён или время ожидания истекло.",!cancellation.IsCancellationRequested&&Volatile.Read(ref disposed)==0);}
        catch(HttpRequestException){return Result<T>.Fail("network-unavailable","Источник недоступен. Проверьте подключение.",true);}
        catch(IOException){return Result<T>.Fail("network-unavailable","Не удалось прочитать ответ источника.",true);}
        catch(ObjectDisposedException){return Result<T>.Fail("module-unavailable","Источник отключён.");}
        catch(Exception error)when(error is JsonException or InvalidDataException or InvalidOperationException or KeyNotFoundException or FormatException or OverflowException){return Result<T>.Fail("unsupported","Источник вернул неподдерживаемые данные.");}
        finally{if(entered)requests.Release();}
    }
    static bool Cursor(string? value,out int page){page=1;return value is null||int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out page)&&page is >=1 and <=1_000_000&&value==page.ToString(CultureInfo.InvariantCulture);}
    static bool ValidReference(ReleaseRef? value)=>value is not null&&value.SourceId==SourceId&&long.TryParse(value.ExternalId,NumberStyles.None,CultureInfo.InvariantCulture,out var id)&&id>0&&value.ExternalId==id.ToString(CultureInfo.InvariantCulture)&&value.Version is not null&&value.Version.Length<=128;
    static long Long(JsonElement value,string key)=>value.GetProperty(key).GetInt64();
    static string Id(JsonElement value){var id=Long(value,"id");return id>0?id.ToString(CultureInfo.InvariantCulture):throw new InvalidDataException();}
    static string Text(JsonElement value,string key,int max)=>OptionalText(value,key,max) is {} text&&!string.IsNullOrWhiteSpace(text)?text:throw new InvalidDataException();
    static string? OptionalText(JsonElement value,string key,int max){if(!value.TryGetProperty(key,out var property)||property.ValueKind==JsonValueKind.Null)return null;var text=property.GetString();if(text is null||text.Length>max||text.Any(c=>char.IsControl(c)&&c is not '\n' and not '\r' and not '\t'))throw new InvalidDataException();return text;}
    static string Title(JsonElement value){var name=value.GetProperty("name");return OptionalText(name,"main",1024) is {} main&&!string.IsNullOrWhiteSpace(main)?main:Text(name,"english",1024);}
    static string SummaryVersion(JsonElement value){var stamp=Text(value,"updated_at",64);if(!DateTimeOffset.TryParse(stamp,CultureInfo.InvariantCulture,DateTimeStyles.None,out var time))throw new InvalidDataException();return "summary:"+time.ToUniversalTime().ToString("O",CultureInfo.InvariantCulture);}
    static JsonElement.ArrayEnumerator Array(JsonElement value,string key,int max){var items=value.GetProperty(key);if(items.ValueKind!=JsonValueKind.Array||items.GetArrayLength()>max)throw new InvalidDataException();return items.EnumerateArray();}
    static void RejectDuplicateProperties(JsonElement element){
        if(element.ValueKind==JsonValueKind.Object){var names=new HashSet<string>(StringComparer.Ordinal);foreach(var item in element.EnumerateObject()){if(!names.Add(item.Name))throw new InvalidDataException();RejectDuplicateProperties(item.Value);}}
        else if(element.ValueKind==JsonValueKind.Array)foreach(var item in element.EnumerateArray())RejectDuplicateProperties(item);
    }
}
