using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using MediaHub.Application.Contracts;
using MediaHub.Desktop;
using MediaHub.Extensibility;

internal static partial class Program {
    static void Until(Func<bool> condition){var end=DateTime.UtcNow.AddSeconds(12);while(!condition()&&DateTime.UtcNow<end){Flush();Thread.Sleep(5);}Assert(condition(),"Source UI timed out");Flush();}
    static bool Has(ShellWindow window,string text)=>Controls<TextBlock>(window).Any(t=>t.Text==text);
    static void RunSourceChecks(string root,string output,ShellWindow original){
        var fake=new UiSource();var opts=new ShellOptions(Path.Combine(root,"src/MediaHub.Desktop/bin/Release/net10.0/extensions"),Path.Combine(output,"source-profile-"+Guid.NewGuid().ToString("N")),false,true,false);
        var w=new ShellWindow(opts,()=>fake);w.Show();Flush();w.Preview("media.video:sites.home");Flush();
        Check("source_is_idle_until_an_explicit_action",()=>Assert(fake.Searches.Count==0&&Has(w,"Найдите релиз")));
        Check("source_search_loading_cancel_and_latest_response",()=>{
            SetQuery(w,"first");Click(w,"Найти");Until(()=>fake.Searches.Count==1);Assert(Has(w,"Получаем данные AniLiberty…"));
            SetQuery(w,"second");Click(w,"Найти");Until(()=>fake.Searches.Count==2);
            fake.Searches[1].Complete(Row("202","Ответ второго запроса"));Until(()=>Controls<Button>(w).Any(b=>AutomationProperties.GetName(b)=="Ответ второго запроса"));
            fake.Searches[0].Complete(Row("101","Поздний старый ответ"));Flush();Thread.Sleep(20);Flush();Assert(!Controls<Button>(w).Any(b=>AutomationProperties.GetName(b)=="Поздний старый ответ"));
            Click(w,"Найти");Until(()=>fake.Searches.Count==3);Click(w,"Отменить запрос");fake.Searches[2].Complete(Row("303","Ответ после отмены"));Flush();Thread.Sleep(20);Flush();Assert(!Controls<Button>(w).Any(b=>AutomationProperties.GetName(b)=="Ответ после отмены"));
        });
        Check("source_empty_and_error_never_fall_back_to_sample_results",()=>{
            Click(w,"Найти");Until(()=>fake.Searches.Count==4);fake.Searches[3].Complete(new Page<SearchItem>([],null));Until(()=>Has(w,"Ничего не найдено"));
            Click(w,"Найти");Until(()=>fake.Searches.Count==5);fake.Searches[4].Finish(Result<Page<SearchItem>>.Fail("network-unavailable","Сеть недоступна.",true));Until(()=>Has(w,"Сеть недоступна."));Assert(!Controls<Button>(w).Any(b=>AutomationProperties.GetName(b)=="Ответ второго запроса"));
        });
        Check("source_details_show_only_provider_data_and_no_fake_download",()=>{
            Click(w,"Повторить");Until(()=>fake.Searches.Count==6);fake.Searches[5].Complete(Row("404","Релиз из источника"));Until(()=>Controls<Button>(w).Any(b=>AutomationProperties.GetName(b)=="Релиз из источника"));Click(w,"Релиз из источника");
            Until(()=>Has(w,"Название из карточки"));Assert(Controls<TextBlock>(w).Count(t=>AutomationProperties.GetHeadingLevel(t)==1)==1);Assert(Has(w,"1.5 · Название серии"));Assert(Controls<ComboBox>(w).Any(c=>AutomationProperties.GetName(c)=="Вариант загрузки"));
            Click(w,"К выбору загрузки");Assert(FindButton(w,"Получить файлы").IsEnabled&&!Controls<Button>(w).Any(b=>AutomationProperties.GetName(b)=="Добавить в очередь"));
        });
        Check("source_broker_denies_other_modules_and_arbitrary_sources",()=>{
            var video=(ISourceExtensionContext)w.Context("media.video");var documents=(ISourceExtensionContext)w.Context("media.documents");
            try{documents.GetSource("aniliberty");throw new Exception("Unexpected grant");}catch(UnauthorizedAccessException){}
            try{video.GetSource("https://arbitrary.invalid");throw new Exception("Unexpected source");}catch(UnauthorizedAccessException){}
        });
        Check("disabled_source_generation_drops_queued_ui_updates",()=>{
            var context=(ISourceExtensionContext)w.Context("media.video");bool changed=false;
            Await(w.Registry.SetEnabledAsync("media.video",false));context.Post(()=>changed=true);Flush();Assert(!changed&&fake.Disposed);
        });
        Await(w.ShutdownAsync());original.Width=1440;original.Height=980;original.Present(1,true);
        Check("all_runtime_routes_are_free_of_seeded_business_data",()=>{
            foreach(var route in original.Registry.Pages.Select(p=>p.Contribution.Id).Concat(["@settings","@style"])){
                original.Preview(route);Flush();var text=string.Join(' ',Controls<TextBlock>(original).Select(t=>t.Text));
                foreach(var seed in new[]{"Spring","Sintel","Tears of Steel","Big Buck Bunny","Экспедиционный журнал","Северный маршрут","420 МБ","демонстрационн","Позиции просмотра и документы сверены"})Assert(!text.Contains(seed,StringComparison.OrdinalIgnoreCase),route+": "+seed);
                Assert(!Controls<Button>(original).Any(b=>(AutomationProperties.GetName(b)??"").StartsWith("Показать ",StringComparison.Ordinal)),"Simulation control on "+route);
            }
            Assert(!Directory.EnumerateFiles(Path.Combine(root,"src/MediaHub.Desktop/bin/Release/net10.0/assets"),"*.webp").Any());
        });
    }
    static void SetQuery(ShellWindow w,string value){Controls<TextBox>(w).Single(t=>AutomationProperties.GetName(t)=="Название на сайте").Text=value;Flush();}
    static Page<SearchItem> Row(string id,string title)=>new([new(new("aniliberty",id,"summary:test"),title,null)],null);
    sealed class UiSource:ISourceProvider,ISourceDetails,IDisposable {
        public readonly List<Pending> Searches=[];public bool Disposed;
        public ValueTask<Result<Page<SearchItem>>> SearchAsync(SourceQuery query,CancellationToken cancellation){var pending=new Pending(query);lock(Searches)Searches.Add(pending);return new(pending.Task);}
        public ValueTask<Result<SourceReleaseDetails>> GetReleaseAsync(ReleaseRef release,CancellationToken cancellation)=>ValueTask.FromResult(Result<SourceReleaseDetails>.Ok(new(new("aniliberty",release.ExternalId,"sha256:"+new string('a',64)),"Название из карточки","Описание источника",2026,[new("episode",1.5m,"Название серии")],[new("torrent:7","1080p",1000,[])],null)));
        public ValueTask<Result<IReadOnlyList<DownloadOption>>> OptionsAsync(ReleaseRef release,CancellationToken cancellation)=>ValueTask.FromResult(Result<IReadOnlyList<DownloadOption>>.Ok([]));
        public void Dispose()=>Disposed=true;
    }
    sealed class Pending(SourceQuery query){
        readonly TaskCompletionSource<Result<Page<SearchItem>>> complete=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public SourceQuery Query=>query;public Task<Result<Page<SearchItem>>> Task=>complete.Task;
        public void Complete(Page<SearchItem> page)=>complete.SetResult(Result<Page<SearchItem>>.Ok(page));
        public void Finish(Result<Page<SearchItem>> result)=>complete.SetResult(result);
    }
}
