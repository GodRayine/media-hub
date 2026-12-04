using System.Text;
using System.Text.Json;
using MediaHub.Application.Contracts;

namespace MediaHub.Hosting;

// Every output becomes an inert DTO; script IDs never select another provider,
// arbitrary host handles, file paths or an executable callback.
public sealed class ScriptSourceProvider(string id,JsonScript script,SourceHttpBroker http,IManagedCapabilityScope owner) : ISourceProvider,ISourceDetails,ISourceLinks {
    (string Id,string Version,JsonElement Data,DateTimeOffset Expires)? releaseCache;
    static string Text(JsonElement node,string name,int max,bool optional=false){
        if(!node.TryGetProperty(name,out var value)){if(optional)return "";throw new PackageException("source-result","В результате отсутствует поле "+name+".");}
        if(value.ValueKind!=JsonValueKind.String)throw new PackageException("source-result","Поле "+name+" должно быть строкой.");string text=value.GetString()!;
        if(text.Length>max||!optional&&string.IsNullOrWhiteSpace(text)||text.Any(c=>char.IsControl(c)&&c is not ('\n' or '\r' or '\t')))throw new PackageException("source-result","Недопустимый размер или значение поля "+name+".");return text;
    }
    static JsonElement[] Array(JsonElement node,string name,int max,bool optional=false){
        if(!node.TryGetProperty(name,out var value)){if(optional)return [];throw new PackageException("source-result","Нет списка "+name+".");}
        if(value.ValueKind!=JsonValueKind.Array||value.GetArrayLength()>max)throw new PackageException("source-result","Слишком большой или неверный список "+name+".");return value.EnumerateArray().ToArray();
    }
    void Ready(){if(!owner.IsCurrent||!owner.Allows(new(Right.SourceHttp,id)))throw new PackageException("source-disabled","Источник отключён или не получил разрешение SourceHttp.");}
    async Task<(JsonElement Data,string Version)> Fetch(string operation,string text,string? cursor,int limit,ReleaseRef? release,CancellationToken ct){
        Ready();using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct,owner.Stopping);ct=stop.Token;
        if(release!=null&&(release.SourceId!=id||release.ExternalId.Length is <1 or >256||release.Version.Length is <1 or >256))throw new PackageException("source-reference","Карточка относится к другому источнику или содержит неверный ID.");
        string? raw=await owner.State.ReadAsync("source-cache",ct);JsonElement cache=raw==null?JsonSerializer.SerializeToElement(new{}):JsonSerializer.Deserialize<JsonElement>(raw);
        var input=new{operation,text,cursor,limit,release,cache};var request=await script.InvokeAsync("request",input,ct);
        if(request.ValueKind!=JsonValueKind.Object||request.EnumerateObject().Any(p=>p.Name!="url"))throw new PackageException("source-request","request должен вернуть только {url: HTTPS-адрес}.");
        var response=await http.GetAsync(Text(request,"url",8192),ct);Ready();
        var parsed=await script.InvokeAsync("parse",new{request=input,response=new{status=response.Status,body=response.Body,contentType=response.ContentType,version=response.Version,url=response.Url}},ct);
        if(parsed.ValueKind!=JsonValueKind.Object)throw new PackageException("source-result","parse должен вернуть объект.");
        Ready();if(parsed.TryGetProperty("cache",out var next)){
            if(next.ValueKind!=JsonValueKind.Object||next.EnumerateObject().Count()>64||Encoding.UTF8.GetByteCount(next.GetRawText())>65536||next.EnumerateObject().Any(p=>p.Name.Length is <1 or >128||p.Name.Any(char.IsControl)))throw new PackageException("source-cache","Кэш источника ограничен64КиБ и64 ключами.");
            await owner.State.WriteAsync("source-cache",next.GetRawText(),ct);
        }
        return(parsed,response.Version);
    }
    static async ValueTask<Result<T>> Result<T>(Func<Task<T>> work){
        try{return MediaHub.Application.Contracts.Result<T>.Ok(await work());}
        catch(PackageException e){return MediaHub.Application.Contracts.Result<T>.Fail(e.Code,e.Message,true);}
        catch(OperationCanceledException){return MediaHub.Application.Contracts.Result<T>.Fail("cancelled","Запрос источника отменён.",true);}
        catch(Exception e)when(e is not OutOfMemoryException){return MediaHub.Application.Contracts.Result<T>.Fail("source-failed","Источник не смог обработать запрос. Проверьте подключение или обновите расширение.",true);}
    }
    public ValueTask<Result<Page<SearchItem>>> SearchAsync(SourceQuery query,CancellationToken ct)=>Result(async()=>{
        if(query.Text==null||query.Text.Length is <1 or >512||query.Limit is <1 or >50||query.Cursor is {Length:>4096})throw new PackageException("source-query","Введите запрос до512 символов; размер страницы1–50.");
        var (data,version)=await Fetch("search",query.Text,query.Cursor,query.Limit,null,ct);var items=Array(data,"items",query.Limit).Select(item=>new SearchItem(new(id,Text(item,"id",256),item.TryGetProperty("version",out _)?Text(item,"version",256):version),Text(item,"title",512),Text(item,"description",8192,true))).ToArray();
        if(items.Select(i=>i.Release.ExternalId).Distinct(StringComparer.Ordinal).Count()!=items.Length)throw new PackageException("source-duplicates","Источник вернул повторные ID карточек.");
        string? cursor=data.TryGetProperty("cursor",out var c)&&c.ValueKind!=JsonValueKind.Null?Text(data,"cursor",4096):null;return new Page<SearchItem>(items,cursor);
    });
    async Task<(JsonElement Data,string Version)> Release(ReleaseRef release,CancellationToken ct){
        Ready();if(release.SourceId!=id)throw new PackageException("source-reference","Другой источник.");
        if(releaseCache is {} cached&&cached.Id==release.ExternalId&&cached.Version==release.Version&&cached.Expires>DateTimeOffset.UtcNow)return(cached.Data,cached.Version);
        var result=await Fetch("release","",null,50,release,ct);releaseCache=(release.ExternalId,result.Version,result.Data,DateTimeOffset.UtcNow.AddSeconds(10));return result;
    }
    static DownloadOption[] Options(JsonElement data)=>Array(data,"options",100,true).Select(option=>{
        long? bytes=null;if(option.TryGetProperty("bytes",out var size)&&size.ValueKind!=JsonValueKind.Null){string raw=Text(option,"bytes",20);if(!long.TryParse(raw,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out var number)||number<0||number.ToString(System.Globalization.CultureInfo.InvariantCulture)!=raw)throw new PackageException("source-bytes","Размер должен быть канонической десятичной строкой.");bytes=number;}
        var files=Array(option,"fileIds",1000).Select(f=>f.ValueKind==JsonValueKind.String&&f.GetString() is {Length:>0 and <=256} s?s:throw new PackageException("source-file-id","Неверный ID файла.")).ToArray();
        return new DownloadOption(Text(option,"id",128),Text(option,"label",512),bytes,files);
    }).ToArray();
    public ValueTask<Result<IReadOnlyList<DownloadOption>>> OptionsAsync(ReleaseRef release,CancellationToken ct)=>Result<IReadOnlyList<DownloadOption>>(async()=>Options((await Release(release,ct)).Data));
    public ValueTask<Result<SourceReleaseDetails>> GetReleaseAsync(ReleaseRef release,CancellationToken ct)=>Result(async()=>{
        var (data,version)=await Release(release,ct);int? year=null;if(data.TryGetProperty("year",out var y)&&y.ValueKind!=JsonValueKind.Null){if(!y.TryGetInt32(out int n)||n is <1 or >9999)throw new PackageException("source-year","Неверный год.");year=n;}
        var episodes=Array(data,"episodes",1000,true).Select(e=>new SourceEpisode(Text(e,"id",256),e.GetProperty("number").GetDecimal(),Text(e,"title",512,true))).ToArray();
        return new SourceReleaseDetails(new(id,release.ExternalId,version),Text(data,"title",512),Text(data,"description",8192,true),year,episodes,Options(data),null);
    });
    public ValueTask<Result<IReadOnlyList<SourceLink>>> LinksAsync(ReleaseRef release,CancellationToken ct)=>Result<IReadOnlyList<SourceLink>>(async()=>{
        var (data,_)=await Release(release,ct);return Array(data,"links",100,true).Select(link=>{
            string address=Text(link,"address",8192);bool magnet=address.StartsWith("magnet:?",StringComparison.OrdinalIgnoreCase)&&!address.Any(char.IsControl);
            if(!magnet&&!WebAddress.TryNormalize(address,out address))throw new PackageException("source-link","Источник вернул неверную HTTP/HTTPS или magnet ссылку.");
            return new SourceLink(Text(link,"id",128),Text(link,"label",512),address);
        }).ToArray();
    });
}
