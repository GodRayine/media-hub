using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure.Sources;

static class SourceChecks {
    const string Release="""{"id":42,"name":{"main":"Ёж и звёзды","english":"Stars"},"description":"Тестовый релиз","year":2026,"updated_at":"2026-11-30T12:00:00Z","is_blocked_by_geo":false,"is_blocked_by_copyrights":false,"episodes":[{"id":"episode-2","ordinal":2,"name":"Вторая","hls_1080":"https://untrusted.invalid/file.m3u8?secret=hidden"},{"id":"episode-1","ordinal":1.5,"name":null}],"torrents":[{"id":7,"hash":"0123456789abcdef0123456789abcdef01234567","size":1000,"quality":{"value":"1080p"},"codec":{"value":"AVC"},"description":"1-2","seeders":1,"magnet":"magnet:?xt=ignored&tr=http://private.invalid"}]}""";
    static string Catalog(string item=Release,int current=1,int total=2)=>"{\"data\":["+item+"],\"meta\":{\"pagination\":{\"current_page\":"+current+",\"total_pages\":"+total+",\"links\":{\"next\":\"http://private.invalid/secret\"}}}}";
    static ReleaseRef Ref(string version="")=>new(AniLibertySource.SourceId,"42",version);
    static void Assert(bool value,string message="Source assertion failed"){if(!value)throw new InvalidOperationException(message);}
    static HttpResponseMessage Json(string json,HttpStatusCode status=HttpStatusCode.OK)=>new(status){Content=new StringContent(json,Encoding.UTF8,"application/json")};
    static async Task<SourceReleaseDetails> Details(AniLibertySource source){var result=await source.GetReleaseAsync(Ref(),default);Assert(result.Success,result.Error?.Code??"");return result.Value!;}

    public static IEnumerable<(string,Func<Task>)> All(){
        yield return ("source_search_encodes_unicode_and_does_not_follow_pagination_urls",async()=>{
            var handler=new Handler((_,_)=>Task.FromResult(Json(Catalog())));using var source=new AniLibertySource(handler);
            var result=await source.SearchAsync(new("Ёж &include=episodes",null,5),default);
            Assert(result.Success&&result.Value!.Items[0].Title=="Ёж и звёзды"&&result.Value.NextCursor=="2");
            var uri=handler.Requests.Single();Assert(uri.Scheme=="https"&&uri.Host=="aniliberty.top"&&uri.Query.Split('&').Length==3&&uri.Query.Contains("%26include%3D",StringComparison.OrdinalIgnoreCase));
        });
        yield return ("source_invalid_queries_ids_and_cross_source_refs_do_not_send_requests",async()=>{
            var handler=new Handler((_,_)=>Task.FromResult(Json(Release)));using var source=new AniLibertySource(handler);
            foreach(var q in new[]{new SourceQuery("a\nb",null,5),new("x","https://evil.invalid",5),new("x","01",5),new("x",null,0),new(new string('x',257),null,5)})Assert((await source.SearchAsync(q,default)).Error?.Code=="invalid-input");
            foreach(var id in new[]{"../42","042","0","-1","9223372036854775808"})Assert((await source.GetReleaseAsync(new(AniLibertySource.SourceId,id,""),default)).Error?.Code=="invalid-input");
            Assert((await source.GetReleaseAsync(new("foreign","42",""),default)).Error?.Code=="invalid-input"&&handler.Requests.Count==0);
        });
        yield return ("source_release_preserves_fractional_episode_numbers_and_versioned_torrent_metadata",async()=>{
            using var source=new AniLibertySource(new Handler((_,_)=>Task.FromResult(Json(Release))));var detail=await Details(source);
            Assert(detail.Episodes.Count==2&&detail.Episodes[0].Number==1.5m&&detail.Episodes[1].ExternalId=="episode-2");
            Assert(detail.Release.Version.StartsWith("sha256:")&&detail.Options.Single().Id=="torrent:7"&&detail.Options[0].Bytes==1000);
            Assert(detail.Options[0].FileIds.Count==0); // Actual file identities require torrent metainfo.
            var json=JsonSerializer.Serialize(detail);Assert(!json.Contains("hidden")&&!json.Contains("magnet:")&&!json.Contains("private.invalid")&&!json.Contains("hls_1080"));
            Assert((await source.OptionsAsync(detail.Release,default)).Success);
        });
        yield return ("source_search_reference_opens_details_but_cannot_directly_plan_options",async()=>{
            var handler=new Handler((r,_)=>Task.FromResult(Json(r.RequestUri!.AbsolutePath.Contains("catalog")?Catalog():Release)));using var source=new AniLibertySource(handler);
            var row=(await source.SearchAsync(new("Stars",null,2),default)).Value!.Items[0];
            Assert(row.Release.Version.StartsWith("summary:")&&(await source.GetReleaseAsync(row.Release,default)).Success);
            Assert((await source.OptionsAsync(row.Release,default)).Error?.Code=="invalid-input");
        });
        yield return ("source_option_manifest_rejects_stale_size_and_ignores_seed_counters",async()=>{
            int calls=0;using var source=new AniLibertySource(new Handler((_,_)=>Task.FromResult(Json(++calls<3?Release.Replace("\"seeders\":1","\"seeders\":999"):Release.Replace("\"size\":1000","\"size\":2000")))));
            var detail=await Details(source);Assert((await source.OptionsAsync(detail.Release,default)).Success);
            Assert((await source.OptionsAsync(detail.Release,default)).Error?.Code=="stale-plan");
        });
        yield return ("source_new_release_summary_is_reported_as_stale",async()=>{
            using var source=new AniLibertySource(new Handler((_,_)=>Task.FromResult(Json(Release))));
            Assert((await source.GetReleaseAsync(Ref("summary:2026-11-29T12:00:00.0000000+00:00"),default)).Error?.Code=="stale-plan");
        });
        yield return ("source_geo_and_copyright_restrictions_block_download_options",async()=>{
            foreach(var field in new[]{"is_blocked_by_geo","is_blocked_by_copyrights"}){
                using var source=new AniLibertySource(new Handler((_,_)=>Task.FromResult(Json(Release.Replace('"'+field+"\":false",'"'+field+"\":true")))));
                var detail=await Details(source);Assert(detail.Availability?.Code=="permission-denied"&&detail.Options.Count==0);
                Assert((await source.OptionsAsync(detail.Release,default)).Error?.Code=="permission-denied");
            }
        });
        yield return ("source_http_errors_are_typed_and_never_expose_response_bodies",async()=>{
            foreach(var (status,code,retry) in new[]{(403,"permission-denied",false),(404,"not-found",false),(422,"invalid-input",false),(429,"quota-exceeded",true),(503,"network-unavailable",true)}){
                using var source=new AniLibertySource(new Handler((_,_)=>Task.FromResult(Json("secret-token-C:/private",(HttpStatusCode)status))));
                var result=await source.GetReleaseAsync(Ref(),default);Assert(result.Error?.Code==code&&result.Error.Retryable==retry&&!JsonSerializer.Serialize(result).Contains("secret-token"));
            }
        });
        yield return ("source_redirect_is_not_treated_as_a_release",async()=>{
            var handler=new Handler((_,_)=>{var response=Json("{}",HttpStatusCode.Redirect);response.Headers.Location=new("http://private.invalid");return Task.FromResult(response);});using var source=new AniLibertySource(handler);
            Assert((await source.GetReleaseAsync(Ref(),default)).Error?.Code=="permission-denied"&&handler.Requests.Count==1);
        });
        yield return ("source_timeout_and_explicit_cancellation_are_distinct",async()=>{
            using var source=new AniLibertySource(new Handler(async(_,ct)=>{await Task.Delay(Timeout.Infinite,ct);return Json(Release);}),TimeSpan.FromMilliseconds(60));
            Assert((await source.GetReleaseAsync(Ref(),default)).Error?.Code=="timeout");
            using var cancelled=new CancellationTokenSource();cancelled.Cancel();Assert((await source.GetReleaseAsync(Ref(),cancelled.Token)).Error?.Code=="cancelled");
        });
        yield return ("source_disposal_disables_new_and_active_requests",async()=>{
            var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var source=new AniLibertySource(new Handler(async(_,ct)=>{started.TrySetResult();await Task.Delay(Timeout.Infinite,ct);return Json(Release);}));
            var task=source.GetReleaseAsync(Ref(),default).AsTask();await started.Task;source.Dispose();
            Assert((await task).Error?.Code=="module-unavailable"&&(await source.GetReleaseAsync(Ref(),default)).Error?.Code=="module-unavailable");source.Dispose();
        });
        yield return ("source_response_shape_duplicate_keys_and_html_are_rejected",async()=>{
            foreach(var json in new[]{"{",Release.Replace("\"id\":42","\"id\":42,\"id\":43"),Release.Replace("\"id\":42","\"id\":43"),Release.Replace("\"torrents\"","\"unknown\""),Release.Replace("episode-2","episode-1"),Release.Replace("episode-2","episode-2\\n"),Release.Replace("0123456789abcdef0123456789abcdef01234567","not-a-hash")}){
                using var source=new AniLibertySource(new Handler((_,_)=>Task.FromResult(Json(json))));Assert((await source.GetReleaseAsync(Ref(),default)).Error?.Code=="unsupported",json[..Math.Min(40,json.Length)]);
            }
            using var html=new AniLibertySource(new Handler((_,_)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("<html>secret</html>")})));Assert((await html.GetReleaseAsync(Ref(),default)).Error?.Code=="unsupported");
        });
        yield return ("source_declared_and_streaming_body_quotas_are_enforced",async()=>{
            using var declared=new AniLibertySource(new Handler((_,_)=>{var result=Json(Release);result.Content.Headers.ContentLength=9*1024*1024;return Task.FromResult(result);}));
            Assert((await declared.GetReleaseAsync(Ref(),default)).Error?.Code=="unsupported");
            using var streaming=new AniLibertySource(new Handler((_,_)=>Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new EndlessContent()})));
            Assert((await streaming.GetReleaseAsync(Ref(),default)).Error?.Code=="unsupported");
        });
        yield return ("source_int64_identity_remains_lossless",async()=>{
            const string id="9223372036854775807";using var source=new AniLibertySource(new Handler((_,_)=>Task.FromResult(Json(Release.Replace("\"id\":42","\"id\":"+id)))));
            var result=await source.GetReleaseAsync(new(AniLibertySource.SourceId,id,""),default);Assert(result.Success&&result.Value!.Release.ExternalId==id);
        });
        yield return ("source_concurrent_requests_are_bounded",async()=>{
            int active=0,maximum=0;var sync=new object();using var source=new AniLibertySource(new Handler(async(_,ct)=>{
                lock(sync){active++;maximum=Math.Max(maximum,active);}try{await Task.Delay(25,ct);return Json(Release);}finally{lock(sync)active--;}
            }));
            var results=await Task.WhenAll(Enumerable.Range(0,8).Select(_=>source.GetReleaseAsync(Ref(),default).AsTask()));Assert(results.All(r=>r.Success)&&maximum==2);
        });
        yield return ("source_network_failures_redact_exception_details",async()=>{
            using var source=new AniLibertySource(new Handler((_,_)=>throw new HttpRequestException("secret /private/path")));
            var result=await source.GetReleaseAsync(Ref(),default);Assert(result.Error?.Code=="network-unavailable"&&!JsonSerializer.Serialize(result).Contains("/private/path"));
        });
    }

    public static async Task LiveAsync(string root){
        using var source=new AniLibertySource();
        var catalog=await source.SearchAsync(new("",null,2),default);Assert(catalog.Success,catalog.Error?.Code??"Catalog failed");
        var first=catalog.Value!.Items.First();var detailResult=await source.GetReleaseAsync(first.Release,default);Assert(detailResult.Success,detailResult.Error?.Code??"Details failed");var detail=detailResult.Value!;
        var text=first.Title.Length<=256?first.Title:first.Title[..64];
        var search=await source.SearchAsync(new(text,null,5),default);Assert(search.Success&&search.Value!.Items.Any(i=>i.Release.ExternalId==first.Release.ExternalId),search.Error?.Code??"Search did not return selected release");
        var options=await source.OptionsAsync(detail.Release,default);Assert(options.Success||detail.Availability is not null,options.Error?.Code??"Options failed");
        var report=new{passed=true,version=typeof(AniLibertySource).Assembly.GetName().Version!.ToString(),recordedAt=DateTimeOffset.UtcNow,releaseId=detail.Release.ExternalId,episodes=detail.Episodes.Count,options=detail.Options.Count,searchReturnsRelease=true,publicMetadataOnly=true,mediaDownloaded=false,authUsed=false};
        await File.WriteAllTextAsync(Path.Combine(root,"validation/stage4-aniliberty-live.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));Console.WriteLine(JsonSerializer.Serialize(report));
    }
    sealed class Handler(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> send):HttpMessageHandler {
        public readonly ConcurrentQueue<Uri> Requests=new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken cancellation){Requests.Enqueue(request.RequestUri!);Assert(request.Method==HttpMethod.Get&&request.Headers.Authorization is null&&!request.Headers.Contains("Cookie"));return send(request,cancellation);}
    }
    sealed class EndlessContent:HttpContent {
        public EndlessContent(){Headers.ContentType=new MediaTypeHeaderValue("application/json");}
        protected override bool TryComputeLength(out long length){length=0;return false;}
        protected override Task SerializeToStreamAsync(Stream stream,TransportContext? context)=>throw new NotSupportedException();
        protected override Task<Stream> CreateContentReadStreamAsync()=>Task.FromResult<Stream>(new EndlessStream());
    }
    sealed class EndlessStream:Stream {
        public override bool CanRead=>true;public override bool CanSeek=>false;public override bool CanWrite=>false;
        public override long Length=>throw new NotSupportedException();public override long Position{get=>0;set=>throw new NotSupportedException();}
        public override int Read(byte[] buffer,int offset,int count){System.Array.Clear(buffer,offset,count);return count;}
        public override ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken cancellationToken=default){cancellationToken.ThrowIfCancellationRequested();buffer.Span.Clear();return ValueTask.FromResult(buffer.Length);}
        public override void Flush(){}public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();public override void SetLength(long value)=>throw new NotSupportedException();public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
    }
}
