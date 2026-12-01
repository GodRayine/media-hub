using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using MediaHub.Desktop;
internal static partial class Program {
    static void RunMediaImportChecks(string root,string output){
        var area=Path.GetFullPath(Path.Combine(output,"media-import-"+Guid.NewGuid().ToString("N")));var media=Path.Combine(area,"app","Media");var source=Path.Combine(area,"Видео семьи");Directory.CreateDirectory(Path.Combine(source,"Сезон01"));File.WriteAllBytes(Path.Combine(source,"clip.mp4"),[1,2]);File.WriteAllBytes(Path.Combine(source,"Сезон01","Очень длинное название домашнего видео за первый день путешествия.mkv"),[3,4]);
        var opts=new ShellOptions(Path.Combine(root,"src/MediaHub.Desktop/bin/Release/net10.0/extensions"),Path.Combine(area,"profile"),false,true,false){MediaRoot=media};var w=new ShellWindow(opts);w.Show();Until(()=>w.Registry.Lifecycle.All(l=>l.Phase==MediaHub.Hosting.ExtensionPhase.Active));w.Preview("media.video:organization.import");Flush();
        Check("import_picker_is_internal_cancellable_and_validates_actual_source",()=>{
            Until(()=>Controls<Button>(w).Any(b=>AutomationProperties.GetName(b)=="Выбрать файл или папку"&&b.IsEnabled));
            Click(w,"Выбрать файл или папку");Until(()=>w.HasOverlay);Click(w,"Отмена");Until(()=>!w.HasOverlay&&Controls<Button>(w).Any(b=>AutomationProperties.GetName(b)=="Выбрать файл или папку"&&b.IsEnabled));Assert(!Directory.Exists(Path.Combine(media,"Видео семьи")));
            Click(w,"Выбрать файл или папку");Until(()=>w.HasOverlay);SiteInput(w,"Путь к файлу или папке видео",Path.Combine(area,"does-not-exist"));Click(w,"Выбрать источник");Until(()=>Has(w,"Источник или папка назначения больше не доступны. Выберите их заново."));Assert(w.HasOverlay);
            SiteInput(w,"Путь к файлу или папке видео",source);Click(w,"Выбрать источник");Until(()=>!w.HasOverlay&&Has(w,"Видео семьи")&&FindButton(w,"Проверить импорт").IsEnabled);
        });
        Check("import_preview_shows_real_files_and_destination_before_copy",()=>{
            SiteInput(w,"Имя новой папки","Семейный архив");Click(w,"Проверить импорт");Until(()=>Controls<Button>(w).Any(b=>AutomationProperties.GetName(b)=="Скопировать в медиатеку"&&b.IsEnabled));Assert(Has(w,Path.Combine(media,"Семейный архив"))&&Has(w,"clip.mp4"));Assert(!Directory.Exists(Path.Combine(media,"Семейный архив"))&&File.Exists(Path.Combine(source,"clip.mp4")));
        });
        Check("import_loaded_preview_fits_both_themes_compact_and_text200",()=>{
            foreach(var dark in new[]{true,false})foreach(var (width,height,scale) in new[]{(320,740,1d),(375,812,1d),(768,1024,1d),(1024,768,1d),(1440,980,1d),(812,375,1d),(320,740,2d),(1440,980,2d)}){
                w.Width=width;w.Height=height;w.Present(scale,dark);Flush();using var bitmap=w.CaptureRenderedFrame();Assert(bitmap!=null);
                foreach(var c in Controls<Control>(w).Where(c=>c is Button or TextBox or TextBlock)){
                    if(c.Bounds.Width<=0||c.Bounds.Height<=0||c is TextBlock&&c.GetVisualAncestors().Any(a=>a is TextBox))continue;var at=c.TranslatePoint(default,w);if(at==null)continue;Assert(at.Value.X>=-1&&at.Value.X+c.Bounds.Width<=w.ClientSize.Width+1,"Import layout overflow "+width+"/"+scale+": "+AutomationProperties.GetName(c));
                }
                layouts.Add(new{route="media-import-loaded",width,height,textScale=scale,dark,passed=true});if(width==1440&&scale==1||width==320&&scale==2)bitmap!.Save(Path.Combine(output,$"media-import-{width}-text{scale}-{(dark?"dark":"light")}.png"),PngBitmapEncoderOptions.Default);
            }
            w.Width=1440;w.Height=980;w.Present(1,true);Flush();
        });
        Check("confirmed_import_copies_real_files_and_opens_imported_folder",()=>{
            Click(w,"Скопировать в медиатеку");Until(()=>Has(w,"Импорт завершён"));Assert(Has(w,"Добавлено файлов: 2 · уже были в назначении: 0"));Assert(File.ReadAllBytes(Path.Combine(source,"clip.mp4")).SequenceEqual(new byte[]{1,2}));Assert(File.Exists(Path.Combine(media,"Семейный архив","clip.mp4")));
            Click(w,"Открыть добавленные видео");Until(()=>Has(w,"clip.mp4"));Assert(Controls<Button>(w).Any(b=>AutomationProperties.GetName(b)=="Семейный архив"));
        });
        Check("repeat_import_reports_existing_files_without_creating_duplicate_copy",()=>{
            w.Preview("media.video:organization.import");Flush();Click(w,"Проверить импорт");Until(()=>Controls<Button>(w).Any(b=>AutomationProperties.GetName(b)=="Подтвердить без копирования"&&b.IsEnabled));Click(w,"Подтвердить без копирования");Until(()=>Has(w,"Добавлено файлов: 0 · уже были в назначении: 2"));Assert(Directory.EnumerateDirectories(media).Count()==1);
        });
        Check("import_destination_conflict_disables_copy_and_preserves_choice",()=>{
            File.WriteAllBytes(Path.Combine(source,"clip.mp4"),[9,9]);w.Preview("media.video:organization.import");Flush();Click(w,"Проверить импорт");Until(()=>Has(w,"Папка назначения уже существует с другим содержимым. Укажите новое имя; существующие файлы не перезаписываются."));Assert(!FindButton(w,"Скопировать в медиатеку").IsEnabled);Assert(File.ReadAllBytes(Path.Combine(media,"Семейный архив","clip.mp4")).SequenceEqual(new byte[]{1,2}));Click(w,"Изменить выбор");Assert(Controls<TextBox>(w).Single(t=>AutomationProperties.GetName(t)=="Имя новой папки").Text=="Семейный архив");
        });
        Await(w.ShutdownAsync());w=new ShellWindow(opts);w.Show();Until(()=>w.Registry.Lifecycle.All(l=>l.Phase==MediaHub.Hosting.ExtensionPhase.Active));w.Preview("media.video:library.home");Until(()=>Has(w,"clip.mp4"));Await(w.ShutdownAsync());
    }
}
