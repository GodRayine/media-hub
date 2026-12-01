using Avalonia.Automation;
using Avalonia.Controls;
using MediaHub.Application.Contracts;
using MediaHub.Desktop;
using MediaHub.Extensibility;
internal static partial class Program {
    static void Until(Func<bool> condition){var end=DateTime.UtcNow.AddSeconds(12);while(!condition()&&DateTime.UtcNow<end){Flush();Thread.Sleep(5);}Assert(condition(),"Site UI timed out");Flush();}
    static bool Has(ShellWindow window,string text)=>Controls<TextBlock>(window).Any(t=>t.Text==text);
    static void SiteInput(ShellWindow w,string label,string value){Controls<TextBox>(w).Single(t=>AutomationProperties.GetName(t)==label).Text=value;Flush();}
    static void RunSourceChecks(string root,string output,ShellWindow original){
        var profile=Path.Combine(output,"sites-profile-"+Guid.NewGuid().ToString("N"));var opts=new ShellOptions(Path.Combine(root,"src/MediaHub.Desktop/bin/Release/net10.0/extensions"),profile,false,true,false);
        var w=new ShellWindow(opts);w.Show();Flush();Until(()=>w.Registry.Lifecycle.All(l=>l.Phase==MediaHub.Hosting.ExtensionPhase.Active));w.Preview("media.video:sites.home");Until(()=>Controls<Button>(w).Any(b=>AutomationProperties.GetName(b)=="Добавить сайт"&&b.IsEnabled));
        Check("sites_start_empty_without_a_bundled_provider",()=>{Assert(Has(w,"Сайтов пока нет"));Assert(!Controls<TextBlock>(w).Any(t=>(t.Text??"").Contains("AniLiberty",StringComparison.OrdinalIgnoreCase)));});
        Check("site_validation_preserves_input_and_adds_normalized_url_without_code",()=>{
            SiteInput(w,"Ссылка на сайт","javascript:alert(1)");Click(w,"Добавить сайт");Assert(Has(w,"Сайтов пока нет"));Assert(Controls<TextBox>(w).Single(t=>AutomationProperties.GetName(t)=="Ссылка на сайт").Text=="javascript:alert(1)");
            SiteInput(w,"Ссылка на сайт","example.org/collection");SiteInput(w,"Название сайта (необязательно)","Мой каталог");Click(w,"Добавить сайт");Until(()=>Has(w,"Мой каталог"));Assert(Has(w,"https://example.org/collection"));
            SiteInput(w,"Ссылка на сайт","https://example.org/collection");Click(w,"Добавить сайт");Assert(Has(w,"Этот адрес уже есть в списке сайтов."));
        });
        Check("saved_site_edit_and_validated_external_launch_preserve_site_list",()=>{
            Click(w,"Изменить Мой каталог");SiteInput(w,"Ссылка на сайт","https://second.invalid/videos");SiteInput(w,"Название сайта (необязательно)","Другой сайт");Click(w,"Сохранить сайт");Until(()=>Has(w,"Другой сайт"));Assert(!Has(w,"Мой каталог"));
            Uri? launched=null;w.ExternalUriLaunch=uri=>{launched=uri;return Task.FromResult(true);};Click(w,"Открыть Другой сайт");Until(()=>launched!=null);Assert(launched!.AbsoluteUri=="https://second.invalid/videos"&&Has(w,"Мои сайты"));
            try{((IExternalLinkContext)w.Context("media.video")).OpenExternal("file:///C:/test");throw new Exception("Unexpected scheme");}catch(ArgumentException){}
            try{((IExternalLinkContext)w.Context("media.documents")).OpenExternal("https://example.org");throw new Exception("Unexpected grant");}catch(UnauthorizedAccessException){}
        });
        Check("bookmark_storage_survives_real_profile_reopen",()=>{
            Await(w.ShutdownAsync());w=new ShellWindow(opts);w.Show();Flush();Until(()=>w.Registry.Lifecycle.All(l=>l.Phase==MediaHub.Hosting.ExtensionPhase.Active));w.Preview("media.video:sites.home");Until(()=>Has(w,"Другой сайт"));Assert(Has(w,"https://second.invalid/videos"));
        });
        Check("source_access_is_not_implicitly_granted_and_stale_generation_cannot_post",()=>{
            var context=(ISourceExtensionContext)w.Context("media.video");Assert(!context.Scope.Allows(new(Right.SourceBrowser,"web"))) ;Assert(context.Scope.Allows(new(Right.OpenExternalLink,"web")));Assert(!context.Scope.Allows(new(Right.SourceHttp,"aniliberty")));
            foreach(var owner in new[]{"media.video","media.documents"})try{((ISourceExtensionContext)w.Context(owner)).GetSource("arbitrary");throw new Exception("Unexpected provider");}catch(UnauthorizedAccessException){}
            bool changed=false;Await(w.Registry.SetEnabledAsync("media.video",false));context.Post(()=>changed=true);Flush();Assert(!changed);Await(w.Registry.SetEnabledAsync("media.video",true));w.Preview("media.video:sites.home");Until(()=>Has(w,"Другой сайт"));
        });
        Check("remove_bookmark_confirmation_can_cancel_and_does_not_remove_files",()=>{
            Click(w,"Удалить Другой сайт");Assert(w.HasOverlay);Click(w,"Отмена");Assert(Has(w,"Другой сайт"));Click(w,"Удалить Другой сайт");Click(w,"Удалить ссылку");Until(()=>Has(w,"Сайтов пока нет"));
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
}
