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
    static void RunStage5Checks(string root,string output){
        var area=Path.GetFullPath(Path.Combine(output,"stage5-"+Guid.NewGuid().ToString("N")));var media=Path.Combine(area,"app","Media");Directory.CreateDirectory(Path.Combine(media,"Series"));
        File.WriteAllBytes(Path.Combine(media,"Series","Show.S01E01.mkv"),[1,2,3]);File.WriteAllBytes(Path.Combine(media,"Series","Show.S01E02.mkv"),[4,5,6]);File.WriteAllText(Path.Combine(media,"Series","Show.S01E01.ru.srt"),"subtitle");
        var png=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAIAAAADCAIAAAA2iEnWAAAAFElEQVR4nGPUcItiYGBgYgADKAUADvoAzpHlY/cAAAAASUVORK5CYII=");File.WriteAllBytes(Path.Combine(media,"Series","cover.png"),png);
        var opts=new ShellOptions(Path.Combine(root,"src/MediaHub.Desktop/bin/Release/net10.0/extensions"),Path.Combine(area,"profile"),false,true,false){MediaRoot=media};var w=new ShellWindow(opts);w.Show();Until(()=>Controls<Button>(w).Any(b=>AutomationProperties.GetName(b)=="Серии: Show"));
        Check("series_catalog_lists_seasons_episodes_and_decodes_real_local_cover",()=>{
            Click(w,"Серии: Show");Until(()=>Has(w,"Show.S01E01.mkv")&&Has(w,"Show.S01E02.mkv"));Assert(Has(w,"S01E01")&&Has(w,"S01E02"));Until(()=>Controls<Image>(w).Any(i=>i.Source!=null));Click(w,"Сведения: Show.S01E01.mkv");Until(()=>Controls<TextBox>(w).Any(t=>AutomationProperties.GetName(t)=="Название видео или сериала"));
        });
        Check("metadata_edit_is_validated_versioned_and_persisted_without_changing_filename",()=>{
            SiteInput(w,"Название видео или сериала","Мой сериал");SiteInput(w,"Сезон (необязательно)","2");SiteInput(w,"Серия (необязательно)","10");SiteInput(w,"Год (необязательно)","2026");SiteInput(w,"Описание","Описание с кириллицей");var viewport=Controls<TextBlock>(w).First(t=>t.Text=="Метаданные").GetVisualAncestors().OfType<ScrollViewer>().First();viewport.Offset=new Vector(0,250);w.Context("media.video").Refresh();w.Context("media.video").Refresh();Flush();Assert(Controls<TextBlock>(w).First(t=>t.Text=="Метаданные").GetVisualAncestors().OfType<ScrollViewer>().First().Offset.Y>=240,$"Immediate refresh reset scroll: {viewport.Offset.Y}");Click(w,"Сохранить метаданные");Until(()=>Has(w,"Сохранены ручные правки.")&&Has(w,"Мой сериал"));Assert(File.Exists(Path.Combine(media,"Series","Show.S01E01.mkv")));Flush();Assert(Controls<TextBlock>(w).First(t=>t.Text=="Метаданные").GetVisualAncestors().OfType<ScrollViewer>().First().Offset.Y>=240,"Metadata save reset scroll");
            SiteInput(w,"Сезон (необязательно)","bad");Click(w,"Сохранить метаданные");Assert(Has(w,"Сезон, серия и год должны быть целыми числами или пустыми."));SiteInput(w,"Сезон (необязательно)","2");Click(w,"Сохранить метаданные");Until(()=>!Has(w,"Сезон, серия и год должны быть целыми числами или пустыми.")&&Controls<Button>(w).Any(b=>AutomationProperties.GetName(b)=="Сохранить метаданные"&&b.IsEnabled));
        });
        Check("library_details_and_organization_preview_fit_both_themes_and_large_text",()=>{
            foreach(var scene in new[]{"details","plan"}){
                if(scene=="plan"){SiteInput(w,"Новое расположение в Media (с расширением)","Мой сериал/Сезон 02/Мой сериал - S02E10.mkv");Click(w,"Проверить размещение");Until(()=>Controls<Button>(w).Any(b=>AutomationProperties.GetName(b)=="Выполнить перенос"&&b.IsEnabled));}
                foreach(var dark in new[]{true,false})foreach(var (width,height,scale) in new[]{(320,740,1d),(375,812,1d),(768,1024,1d),(1024,768,1d),(1440,980,1d),(812,375,1d),(320,740,2d),(1440,980,2d)}){
                    w.Width=width;w.Height=height;w.Present(scale,dark);Flush();using var bitmap=w.CaptureRenderedFrame();Assert(bitmap!=null);
                    foreach(var c in Controls<Control>(w).Where(c=>c is Button or TextBox or TextBlock or ComboBox)){
                        if(c.Bounds.Width<=0||c.Bounds.Height<=0||c is TextBlock&&c.GetVisualAncestors().Any(a=>a is TextBox or ComboBox))continue;var at=c.TranslatePoint(default,w);if(at==null)continue;Assert(at.Value.X>=-1&&at.Value.X+c.Bounds.Width<=w.ClientSize.Width+1,"Stage5 overflow "+scene+" "+width+"/"+scale+": "+AutomationProperties.GetName(c)+" "+c.Bounds);
                    }
                    layouts.Add(new{route="stage5-"+scene,width,height,textScale=scale,dark,passed=true});if(width==1440&&scale==1||width==320&&scale==2)bitmap!.Save(Path.Combine(output,$"stage5-{scene}-{width}-text{scale}-{(dark?"dark":"light")}.png"),PngBitmapEncoderOptions.Default);
                }
                w.Width=1440;w.Height=980;w.Present(1,true);Flush();
            }
        });
        Check("organization_ui_moves_companions_after_preview_and_offers_recovery",()=>{
            Click(w,"Выполнить перенос");Until(()=>!File.Exists(Path.Combine(media,"Series","Show.S01E01.mkv")));Until(()=>Controls<Button>(w).Any(b=>AutomationProperties.GetName(b)=="Проверить размещение"&&b.IsEnabled));Assert(File.Exists(Path.Combine(media,"Мой сериал","Сезон 02","Мой сериал - S02E10.mkv")));Assert(File.Exists(Path.Combine(media,"Мой сериал","Сезон 02","Мой сериал - S02E10.ru.srt")));
            Click(w,"В медиатеку");Until(()=>Controls<Button>(w).Any(b=>AutomationProperties.GetName(b)=="Восстановить: Show.S01E01.mkv"));Click(w,"Восстановить: Show.S01E01.mkv");Until(()=>File.Exists(Path.Combine(media,"Series","Show.S01E01.mkv")));Assert(File.Exists(Path.Combine(media,"Мой сериал","Сезон 02","Мой сериал - S02E10.mkv")));Until(()=>Controls<CheckBox>(w).Any(c=>AutomationProperties.GetName(c)=="Только дубликаты"));Controls<CheckBox>(w).Single(c=>AutomationProperties.GetName(c)=="Только дубликаты").IsChecked=true;Until(()=>Has(w,"Show.S01E01.mkv")&&Has(w,"Мой сериал - S02E10.mkv"));
        });
        Check("manual_cover_picker_rejects_bad_image_and_accepts_real_png_inside_overlay",()=>{
            var context=(ILibraryContext)w.Context("media.video");var pending=context.Library!.ReadAsync(default).AsTask();Await(pending);var selected=pending.Result.Value!.Videos.Single(v=>v.FileName=="Show.S01E01.mkv");w.Context("media.video").Navigate("media.video:library.detail",new Dictionary<string,string>{{"id",selected.Id.ToString()}});Flush();Until(()=>Controls<Button>(w).Any(b=>AutomationProperties.GetName(b)=="Выбрать обложку"&&b.IsEnabled));Click(w,"Выбрать обложку");Until(()=>w.HasOverlay);
            var bad=Path.Combine(area,"bad.png");File.WriteAllBytes(bad,[1,2,3]);SiteInput(w,"Путь к обложке",bad);Click(w,"Применить обложку");Until(()=>Has(w,"Проверьте значения полей и путь назначения."));Assert(w.HasOverlay);
            SiteInput(w,"Путь к обложке",Path.Combine(media,"Series","cover.png"));Click(w,"Применить обложку");Until(()=>!w.HasOverlay);Until(()=>Controls<Image>(w).Any(i=>i.Source!=null));
        });
        Guid missingId=Guid.Empty;
        Check("missing_file_ui_retains_metadata_and_relinks_only_matching_content",()=>{
            var context=(ILibraryContext)w.Context("media.video");var read=context.Library!.ReadAsync(default).AsTask();Await(read);var row=read.Result.Value!.Videos.Single(v=>v.FileName=="Show.S01E02.mkv");missingId=row.Id;var missing=Path.Combine(media,"Series","Show.S01E02.mkv");File.Delete(missing);var refresh=context.Library.RefreshAsync(true,default).AsTask();Await(refresh);w.Context("media.video").Navigate("media.video:library.detail",new Dictionary<string,string>{{"id",row.Id.ToString()}});Flush();Until(()=>Has(w,"Файл отсутствует или недоступен — запись и правки сохранены."));Until(()=>Controls<Button>(w).Any(b=>AutomationProperties.GetName(b)=="Найти файл"&&b.IsEnabled));Click(w,"Найти файл");Until(()=>w.HasOverlay);
            var wrong=Path.Combine(area,"wrong.mkv");File.WriteAllBytes(wrong,[9]);SiteInput(w,"Путь к найденному видео",wrong);Click(w,"Связать с видео");Until(()=>Has(w,"Это другой файл: контрольная сумма не совпала. Выберите исходное видео или импортируйте новый материал."));
            var found=Path.Combine(area,"found.mkv");File.WriteAllBytes(found,[4,5,6]);SiteInput(w,"Путь к найденному видео",found);Click(w,"Связать с видео");Until(()=>!w.HasOverlay&&Has(w,"Файл доступен"));Assert(File.Exists(found));
        });
        Await(w.ShutdownAsync());w=new ShellWindow(opts);w.Show();Until(()=>w.Registry.Lifecycle.Count==3&&w.Registry.Lifecycle.All(l=>l.Phase==MediaHub.Hosting.ExtensionPhase.Active));var loaded=(ILibraryContext)w.Context("media.video");Until(()=>loaded.Library!=null);var final=loaded.Library!.ReadAsync(default).AsTask();Await(final);Assert(final.Result.Value!.Videos.Any(v=>v.Id==missingId&&v.Availability=="available"));Assert(final.Result.Value.Videos.Any(v=>v.Metadata.Title=="Мой сериал"&&v.Metadata.Episode==10&&v.Metadata.Description=="Описание с кириллицей"));Await(w.ShutdownAsync());
    }
}
