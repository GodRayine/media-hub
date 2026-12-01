using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using MediaHub.Application.Contracts;
using MediaHub.Desktop;
using MediaHub.Extensibility;
internal static partial class Program {
    static void RunMediaDirectoryChecks(string root,string output){
        var area=Path.GetFullPath(Path.Combine(output,"media-directory-"+Guid.NewGuid().ToString("N")));var media=Path.Combine(area,"app","Media");
        var opts=new ShellOptions(Path.Combine(root,"src/MediaHub.Desktop/bin/Release/net10.0/extensions"),Path.Combine(area,"profile"),false,true,false){MediaRoot=media};
        var w=new ShellWindow(opts);w.Show();Flush();Until(()=>w.Registry.Lifecycle.All(l=>l.Phase==MediaHub.Hosting.ExtensionPhase.Active));w.Preview("media.video:library.home");Until(()=>Has(w,"Здесь пока нет видео"));
        Check("media_ui_uses_physical_folders_instead_of_fixed_movie_series_filters",()=>{
            Assert(Directory.Exists(media)&&Has(w,media));Assert(!Controls<Button>(w).Any(b=>AutomationProperties.GetName(b) is "Фильмы" or "Сериалы"));
            Directory.CreateDirectory(Path.Combine(media,"Личные съёмки"));Until(()=>Controls<Button>(w).Any(b=>AutomationProperties.GetName(b)=="Личные съёмки"));
            Click(w,"Обновить папки");Until(()=>FindButton(w,"Обновить папки").IsEnabled);
        });
        Check("media_ui_creates_folders_and_preserves_invalid_name_for_correction",()=>{
            SiteInput(w,"Название новой папки","../escape");Click(w,"Создать папку");Until(()=>Has(w,"Введите одно имя папки без точек в начале, разделителей и служебных символов."));Assert(Controls<TextBox>(w).Single(t=>AutomationProperties.GetName(t)=="Название новой папки").Text=="../escape");
            SiteInput(w,"Название новой папки","Архив семьи");Click(w,"Создать папку");Until(()=>Controls<Button>(w).Any(b=>AutomationProperties.GetName(b)=="Архив семьи"));Assert(Directory.Exists(Path.Combine(media,"Архив семьи")));
        });
        Check("media_ui_filters_real_video_files_and_handles_removed_selected_folder",()=>{
            File.WriteAllBytes(Path.Combine(media,"root.mp4"),[1]);File.WriteAllBytes(Path.Combine(media,"Архив семьи","family.mkv"),[2]);File.WriteAllBytes(Path.Combine(media,"Личные съёмки","travel.mp4"),[3]);Until(()=>Has(w,"family.mkv"));Assert(!Has(w,"root.mp4")&&!Has(w,"travel.mp4"));Click(w,"Все видео");Until(()=>Has(w,"root.mp4")&&Has(w,"travel.mp4"));Click(w,"Архив семьи");Until(()=>!Has(w,"root.mp4")&&Has(w,"family.mkv"));
            var selected=Path.GetFullPath(Path.Combine(media,"Архив семьи"));Assert(Path.GetDirectoryName(selected)==Path.GetFullPath(media));Directory.Delete(selected,true);Until(()=>Has(w,"Выбранная папка удалена. Показаны все видео.")&&Has(w,"root.mp4"));Assert(!Controls<Button>(w).Any(b=>AutomationProperties.GetName(b)=="Архив семьи"));
        });
        Check("download_default_and_picker_start_at_media_instead_of_os_downloads",()=>{
            Click(w,"Открыть загрузки");Until(()=>Directory.Exists(media));w.Preview("media.video:downloads.plan");
            var context=(IMediaDirectoryContext)w.Context("media.video");var target=context.MediaDirectory!.DownloadTargetAsync(null,default).AsTask();Await(target);Assert(target.Result.Value!.DisplayName==media);
            var pick=context.PickDownloadRootAsync(default).AsTask();Until(()=>w.HasOverlay);Assert(Controls<TextBox>(w).Single(t=>AutomationProperties.GetName(t)=="Путь папки загрузки").Text==media);Click(w,"Отмена");Await(pick);Assert(pick.Result.Error?.Code=="cancelled");
        });
        Check("media_directory_loaded_content_fits_compact_and_large_text_layouts",()=>{
            Directory.CreateDirectory(Path.Combine(media,"Очень длинное название папки с домашними видеозаписями за несколько лет"));w.Preview("media.video:library.home");Until(()=>Controls<Button>(w).Any(b=>(AutomationProperties.GetName(b)??"").StartsWith("Очень длинное")));
            foreach(var dark in new[]{true,false})foreach(var (width,height,scale) in new[]{(320,740,1d),(375,812,1d),(768,1024,1d),(1024,768,1d),(1440,980,1d),(812,375,1d),(320,740,2d),(1440,980,2d)}){
                w.Width=width;w.Height=height;w.Present(scale,dark);Flush();using var bitmap=w.CaptureRenderedFrame();Assert(bitmap!=null);
                foreach(var c in Controls<Control>(w).Where(c=>c is Button or TextBox or TextBlock)){
                    if(c.Bounds.Width<=0||c.Bounds.Height<=0||c is TextBlock&&c.GetVisualAncestors().Any(a=>a is TextBox))continue;var at=c.TranslatePoint(default,w);if(at==null)continue;Assert(at.Value.X>=-1&&at.Value.X+c.Bounds.Width<=w.ClientSize.Width+1,"Media layout overflow: "+width+"/"+scale+" "+AutomationProperties.GetName(c));
                }
                layouts.Add(new{route="media-directory-loaded",width,height,textScale=scale,dark,passed=true});if(width==1440&&scale==1||width==320&&scale==2)bitmap!.Save(Path.Combine(output,$"media-directory-{width}-text{scale}-{(dark?"dark":"light")}.png"),PngBitmapEncoderOptions.Default);
            }
        });
        Await(w.ShutdownAsync());w=new ShellWindow(opts);w.Show();Until(()=>w.Registry.Lifecycle.All(l=>l.Phase==MediaHub.Hosting.ExtensionPhase.Active));w.Preview("media.video:library.home");Until(()=>Has(w,"root.mp4"));Assert(Controls<Button>(w).Any(b=>AutomationProperties.GetName(b)=="Личные съёмки"));Await(w.ShutdownAsync());
    }
}
