using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using MediaHub.Application.Contracts;
using MediaHub.Desktop;
using MediaHub.Extensibility;
internal static partial class Program {
    static void RunStage6Checks(string root,string output){
        var area=Path.Combine(output,"player-"+Guid.NewGuid().ToString("N"));var media=Path.GetFullPath(Path.Combine(area,"Media"));Directory.CreateDirectory(media);File.WriteAllBytes(Path.Combine(media,"Local.S01E01.mkv"),[1,2,3]);
        var w=new ShellWindow(new(Path.Combine(root,"src/MediaHub.Desktop/bin/Release/net10.0/extensions"),Path.Combine(area,"profile"),false,true,false){MediaRoot=media,NativePlayback=false});w.Show();
        Until(()=>Has(w,"Local.S01E01.mkv"));Click(w,"Сведения: Local.S01E01.mkv");Until(()=>Has(w,"Открыть просмотр"));
        Check("local_playback_action_opens_host_player_with_named_controls_without_autoplay",()=>{
            Click(w,"Открыть просмотр");Until(()=>Controls<LocalPlayer>(w).Any());Assert(Has(w,"Воспроизвести")&&Controls<Slider>(w).Any(s=>AutomationProperties.GetName(s)=="Позиция видео"));
            var player=Controls<LocalPlayer>(w).Single();w.Context("media.video").Refresh();Flush();Assert(ReferenceEquals(Controls<LocalPlayer>(w).Single(),player));Assert(player.PositionMs==0);
            var seek=Controls<Slider>(w).Single(s=>AutomationProperties.GetName(s)=="Позиция видео");var point=seek.TranslatePoint(new Point(seek.Bounds.Width/2,seek.Bounds.Height/2),w)!.Value;
            w.MouseDown(point,MouseButton.Left,RawInputModifiers.None);w.MouseUp(point,MouseButton.Left,RawInputModifiers.None);Flush();
            Until(()=>Controls<Button>(w).Any(b=>b.IsEnabled&&AutomationProperties.GetName(b) is "Воспроизвести" or "Повторить воспроизведение"));
            Assert(!Has(w,"Не удалось воспроизвести видео. Проверьте файл и повторите попытку."),"Slider input accessed UI state from the worker thread");
        });
        Check("playback_primitive_denies_other_modules_and_headless_controls_fail_clearly",()=>{
            var renderer=new ViewRenderer(w);Assert(renderer.Render(V.LocalPlayer(Guid.NewGuid()),w.Context("media.documents")) is TextBlock t&&t.Text!.Contains("Нет разрешения"));
            Click(w,"Воспроизвести");Until(()=>Has(w,"Воспроизведение доступно в Windows-приложении."));
        });
        Check("player_fullscreen_escape_restores_same_controller_and_hotkeys_ignore_text_input",()=>{
            var player=Controls<LocalPlayer>(w).Single();Click(w,"Во весь экран");Flush();Assert(player.Fullscreen&&Controls<LocalPlayer>(w).Single()==player);
            w.KeyPress(Key.Escape,RawInputModifiers.None,PhysicalKey.Escape,null);Flush();Assert(!player.Fullscreen&&Controls<LocalPlayer>(w).Single()==player);
            Assert(!player.HandlePlaybackKey(Key.Space,KeyModifiers.None,new TextBox()));Assert(!player.HandlePlaybackKey(Key.Right,KeyModifiers.Control,null));
            Click(w,"Дорожки и настройки");Assert(Controls<ComboBox>(w).Any(c=>AutomationProperties.GetName(c)=="Аудиодорожка"));
            Click(w,"Добавить субтитры");Until(()=>Has(w,"Внешние субтитры"));Assert(Controls<TextBox>(w).Any(t=>AutomationProperties.GetName(t)=="Путь к субтитрам"));Click(w,"Отмена");
        });
        Check("player_controls_fit_both_themes_compact_and_large_text",()=>{
            foreach(var dark in new[]{true,false})foreach(var (width,height,scale) in new[]{(320,740,1d),(375,812,1d),(768,1024,1d),(1024,768,1d),(1440,980,1d),(812,375,1d),(320,740,2d),(1440,980,2d)}){
                w.Width=width;w.Height=height;w.Present(scale,dark);Flush();if(!Controls<ComboBox>(w).Any())Click(w,"Дорожки и настройки");Assert(Controls<TextBlock>(w).First(t=>t.Classes.Contains("type-display")).FontSize==Typography.Size("display"),"Player typography did not follow text scale");using var bitmap=w.CaptureRenderedFrame();Assert(bitmap!=null);foreach(var control in Controls<Control>(w).Where(c=>c is Button or Slider or ComboBox)){
                    var point=control.TranslatePoint(default,w);if(point!=null&&control.Bounds.Width>0)Assert(point.Value.X>=-1&&point.Value.X+control.Bounds.Width<=w.ClientSize.Width+1,"Player control overflow");
                }
                layouts.Add(new{route="local-player",width,height,textScale=scale,dark,passed=true});if((width==1440&&scale==1&&dark)||(width==320&&scale==2&&!dark))bitmap!.Save(Path.Combine(output,$"player-{width}-text{scale}-{(dark?"dark":"light")}.png"),PngBitmapEncoderOptions.Default);
            }
        });
        Await(w.ShutdownAsync());
    }
}
