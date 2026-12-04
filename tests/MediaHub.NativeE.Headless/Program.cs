using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MediaHub.NativeE;

static class Program
{
    static readonly List<object> checks=new();
    static readonly List<object> frames=new();
    static string output="";
    static void Assert(bool condition,string message)
    { if(!condition)throw new InvalidOperationException(message);checks.Add(new{check=message,passed=true}); }
    static void Flush()=>Dispatcher.UIThread.RunJobs();
    static IEnumerable<T> Visible<T>(Window w) where T:Control=>w.GetVisualDescendants().OfType<T>().Where(c=>c.IsEffectivelyVisible);
    static Button Button(Window w,string name)=>Visible<Button>(w).First(b=>b.IsEffectivelyEnabled&&AutomationProperties.GetName(b)==name);
    static Point Center(Control c,Window w)=>c.TranslatePoint(new Point(c.Bounds.Width/2,c.Bounds.Height/2),w)??throw new InvalidOperationException("No layout: "+c);
    // These are Avalonia.Headless virtual-device events, never Windows SendInput.
    static void Click(Window w,string name)
    {
        var b=Button(w,name);var p=Center(b,w);
        w.MouseMove(p,RawInputModifiers.None);w.MouseDown(p,MouseButton.Left,RawInputModifiers.None);w.MouseUp(p,MouseButton.Left,RawInputModifiers.None);Flush();
    }
    static void Press(Window w,Key key,RawInputModifiers modifiers=RawInputModifiers.None)
    { w.KeyPress(key,modifiers,PhysicalKey.None,null);w.KeyRelease(key,modifiers,PhysicalKey.None,null);Flush(); }
    static bool Has(Window w,string text)=>Visible<TextBlock>(w).Any(t=>t.Text==text);
    static ContentPresenter Presenter(Button b)=>b.GetVisualDescendants().OfType<ContentPresenter>().First(p=>p.Name=="PART_ContentPresenter");
    static string ColorOf(IBrush? brush)=>brush is ISolidColorBrush c?c.Color.ToString():brush?.ToString()??"null";
    static void Save(Window w,string name)
    {
        Flush();using var frame=w.CaptureRenderedFrame()??throw new InvalidOperationException("No Skia frame");
        var path=Path.Combine(output,name+".png");frame.Save(path,PngBitmapEncoderOptions.Default);
        frames.Add(new{name,file=name+".png",width=frame.PixelSize.Width,height=frame.PixelSize.Height,sha256=Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)))});
        Console.WriteLine("RENDER "+name+" "+frame.PixelSize);
    }
    static void CaptionAlignment(Window w,string context)
    {
        var measured=0;
        foreach(var b in Visible<Button>(w).Where(b=>b.IsEffectivelyEnabled))
        {
            // Module buttons deliberately stack an icon above their label.
            if(b.Content is StackPanel{Orientation:Orientation.Vertical})continue;
            foreach(var text in b.GetVisualDescendants().OfType<TextBlock>())
            {
                var p=text.TranslatePoint(default,b);if(p==null||text.Bounds.Height<=0)continue;
                Assert(Math.Abs(p.Value.Y+text.Bounds.Height/2-b.Bounds.Height/2)<=1,context+": caption centered: "+AutomationProperties.GetName(b));measured++;
            }
        }
        Assert(measured>0,context+": captions measured");
    }
    static void SliderClearance(Window w,string context)
    {
        foreach(var slider in Visible<Slider>(w))
        {
            var thumb=slider.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.Thumb>().First();var p=thumb.TranslatePoint(default,slider)!.Value;
            Assert(p.Y>=0&&p.Y+thumb.Bounds.Height<=slider.Bounds.Height,context+": full slider thumb fits its control: "+AutomationProperties.GetName(slider)+$" [{p.Y},{thumb.Bounds.Height},{slider.Bounds.Height}]");
        }
    }
    static void ImportDialog(Window w,string prefix)
    {
        var opener=Button(w,"Импортировать");opener.Focus();
        var primary=Visible<Button>(w).FirstOrDefault(b=>AutomationProperties.GetName(b)?.StartsWith("Продолжить с")==true);
        var normal=primary==null?null:ColorOf(Presenter(primary).Background);
        Click(w,"Импортировать");
        if(primary!=null)Assert(!primary.IsEffectivelyEnabled&&ColorOf(Presenter(primary).Background)==normal,prefix+": modal preserves primary fill and blocks background");
        Assert(w.FocusManager!.GetFocusedElement()==Button(w,"Отмена"),prefix+": modal initial focus");
        Press(w,Key.Tab);Assert(w.FocusManager.GetFocusedElement()==Button(w,"Предпросмотр"),prefix+": Tab to accept");
        CaptionAlignment(w,prefix+" dialog");Save(w,prefix+"-dialog");
        var accept=Button(w,"Предпросмотр");w.MouseMove(Center(accept,w),RawInputModifiers.None);Flush();
        Assert(ColorOf(Presenter(accept).Background)==ColorOf(Kit.Brush("accentHover")),prefix+": primary hover retains semantic accent");
        Press(w,Key.Escape);Assert(!Has(w,"Импорт в медиатеку")&&w.FocusManager.GetFocusedElement()==opener,prefix+": Escape closes dialog and restores focus");
    }
    static void InspectorClearance(Window w,string prefix)
    {
        var scroll=Visible<ScrollViewer>(w).SingleOrDefault(c=>c.Name=="InspectorScroll");if(scroll==null)return;
        var bar=scroll.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ScrollBar>().Single(b=>b.Name=="PART_VerticalScrollBar");
        var left=bar.TranslatePoint(default,w)!.Value.X;
        foreach(var b in ((Control)scroll.Content!).GetVisualDescendants().OfType<Button>())
        {
            var right=b.TranslatePoint(default,w)!.Value.X+b.Bounds.Width;
            Assert(left-right>=8,prefix+": inspector action stays clear of scrollbar: "+AutomationProperties.GetName(b));
        }
        Assert(!scroll.AllowAutoHide,prefix+": inspector scrollbar has stable gutter");
    }
    static void LibraryRevision(Window w,string prefix)
    {
        var header=Visible<Border>(w).Single(c=>c.Name=="LibraryHeader");
        Assert(header.Bounds.Height<=50,prefix+": compact single-row library header");
        Assert(!Has(w,"Видео из папок Media")&&!Has(w,"Все папки"),prefix+": duplicate folder command and header explanation removed");
        foreach(var name in new[]{"Импортировать","Торрент / magnet"})
        {
            var action=Button(w,name);Assert(action.Content is Image,prefix+": toolbar action has icon only: "+name);
            Assert(Center(action,w).X>Center(header,w).X,prefix+": toolbar action aligned right: "+name);
        }
        var info=Visible<TextBlock>(w).Single(c=>c.Text=="6 видео     Папки и файлы на этом компьютере");
        Assert(info.TranslatePoint(default,w)!.Value.Y>w.Bounds.Height-25,prefix+": file summary in app footer");
        Click(w,"Скрыть правую панель");Assert(!Visible<ScrollViewer>(w).Any(c=>c.Name=="InspectorScroll"),prefix+": right pane fully collapsed");Save(w,prefix+"-properties-hidden");
        Click(w,"Показать правую панель");Assert(Has(w,"Свойства"),prefix+": right pane restored from its own edge");
        var tree=Visible<TreeView>(w).Single();var parent=tree.Items.OfType<TreeViewItem>().Single(c=>c.Tag is string path&&path=="Короткий метр");
        Assert(parent.Items.Count==1,prefix+": folder tree has nested directory");
        var child=(TreeViewItem)parent.Items[0]!;tree.SelectedItem=child;Flush();
        Assert(Visible<ListBox>(w).Single().Items.Count==1,prefix+": child folder filters library");
        tree.SelectedItem=parent;Flush();Assert(Visible<ListBox>(w).Single().Items.Count==2,prefix+": parent folder includes descendant files");
        parent.IsExpanded=false;Flush();Assert(!child.IsEffectivelyVisible,prefix+": folder branch collapses");parent.IsExpanded=true;Flush();
        Click(w,"Медиатека");
    }
    static void Player(Window w,string prefix)
    {
        Click(w,"Продолжить");
        Assert(Visible<Button>(w).Count(b=>AutomationProperties.GetName(b)=="Настройки плеера")==1,prefix+": player has one settings entry");
        Assert(Visible<Slider>(w).Count(s=>AutomationProperties.GetName(s)=="Позиция просмотра в прототипе")==1,prefix+": player has one timeline");
        var viewport=Visible<Border>(w).Single(c=>c.Name=="PlayerViewport");
        var seek=Visible<Slider>(w).Single(s=>AutomationProperties.GetName(s)=="Позиция просмотра в прототипе");
        Assert(seek.TranslatePoint(default,w)!.Value.Y+seek.Bounds.Height<=Center(Button(w,"Пауза"),w).Y,prefix+": classic timeline above transport buttons");
        var viewportTop=viewport.TranslatePoint(default,w)!.Value.Y;
        Assert(seek.TranslatePoint(default,w)!.Value.Y>=viewportTop&&Center(Button(w,"Пауза"),w).Y<viewportTop+viewport.Bounds.Height,prefix+": YouTube-style controls overlay video surface");
        Assert(!Visible<Slider>(w).Any(c=>c.Name=="VolumeSlider"),prefix+": player volume hidden without hover");
        var volumeIcon=Button(w,"Выключить или включить звук");w.MouseMove(Center(volumeIcon,w),RawInputModifiers.None);Flush();
        var volume=Visible<Slider>(w).Single(c=>c.Name=="VolumeSlider");
        Assert(volume.IsEffectivelyVisible,prefix+": volume appears on icon hover");
        var thumb=volume.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.Thumb>().First();
        Assert(Math.Abs(Center(thumb,w).Y-Center(volumeIcon,w).Y)<=1,prefix+": volume track aligned with icon center");
        var gap=new Point(Center(volumeIcon,w).X+19,Center(volumeIcon,w).Y);w.MouseMove(gap,RawInputModifiers.None);Flush();
        Assert(volume.IsEffectivelyVisible,prefix+": volume remains through icon-to-slider gap");
        w.MouseMove(Center(volume,w),RawInputModifiers.None);Flush();Assert(volume.IsEffectivelyVisible,prefix+": volume stays while pointer over slider");
        SliderClearance(w,prefix+" hover");Save(w,prefix+"-volume-hover");
        w.MouseMove(new Point(20,120),RawInputModifiers.None);Flush();Assert(!volume.IsEffectivelyVisible,prefix+": volume hides after leaving icon and slider");
        Click(w,"Следующее видео");Click(w,"Предыдущее видео");
        viewport=Visible<Border>(w).Single(c=>c.Name=="PlayerViewport");
        seek=Visible<Slider>(w).Single(s=>AutomationProperties.GetName(s)=="Позиция просмотра в прототипе");
        seek.Value=0;Click(w,"Вперёд на 30 секунд");Click(w,"Назад на 10 секунд");
        Assert(Visible<TextBlock>(w).Single(c=>c.Name=="TransportElapsed").Text=="00:20",prefix+": exact time after +30 and -10 does not lose a second to floating point");
        seek.Value=40;Flush();var before=seek.Value;var elapsedText=Visible<TextBlock>(w).Single(c=>c.Name=="TransportElapsed");
        Click(w,"Вперёд на 30 секунд");Assert(seek.Value>before&&elapsedText.Text!=null,prefix+": forward seek updates active timeline");
        var forward=seek.Value;Click(w,"Назад на 10 секунд");Assert(seek.Value<forward&&seek.Value>before,prefix+": backward seek moves by smaller interval");
        seek.Value=0;Click(w,"Назад на 10 секунд");Assert(seek.Value==0,prefix+": backward seek clamps to start");
        seek.Value=100;Click(w,"Вперёд на 30 секунд");Assert(seek.Value==100,prefix+": forward seek clamps to end");seek.Value=before;Flush();
        SliderClearance(w,prefix+" player");Save(w,prefix+"-player");Click(w,"Настройки плеера");
        Assert(Button(w,"Пауза").IsEffectivelyEnabled,prefix+": player popup does not disable or dim playback");
        var menu=Visible<Border>(w).Single(c=>c.Name=="PlayerMenu");var pos=menu.TranslatePoint(default,w)!.Value;
        Assert(pos.X>=0&&pos.Y>=0&&pos.X+menu.Bounds.Width<=w.Bounds.Width&&pos.Y+menu.Bounds.Height<=w.Bounds.Height,prefix+": popup stays within window");
        Save(w,prefix+"-menu");Press(w,Key.Down);
        Assert(w.FocusManager!.GetFocusedElement()==Button(w,"Аудиодорожка"),prefix+": arrow key navigates popup");
        Click(w,"Скорость воспроизведения");Save(w,prefix+"-speed");Click(w,"1,5×");
        Assert(!Visible<Border>(w).Any(c=>c.Name=="PlayerMenu"),prefix+": choosing speed closes popup");
        Assert(w.FocusManager!.GetFocusedElement()==Button(w,"Настройки плеера"),prefix+": selection restores focus to gear");
        Click(w,"Настройки плеера");Assert(Has(w,"1,5×"),prefix+": speed choice retained");Press(w,Key.Escape);
        Assert(Visible<Border>(w).Any(c=>c.Name=="PlayerViewport"),prefix+": Escape dismisses popup before leaving player");
        Click(w,"Настройки плеера");var outside=Center(viewport,w);outside=new Point(80,outside.Y);
        w.MouseMove(outside,RawInputModifiers.None);w.MouseDown(outside,MouseButton.Left,RawInputModifiers.None);w.MouseUp(outside,MouseButton.Left,RawInputModifiers.None);Flush();
        Assert(!Visible<Border>(w).Any(c=>c.Name=="PlayerMenu"),prefix+": outside click dismisses popup");
        Click(w,"Настройки плеера");Click(w,"Субтитры");Click(w,"Русские");
        Click(w,"Настройки плеера");Assert(Has(w,"Русские"),prefix+": subtitle choice retained");
        Click(w,"Синхронизация");Click(w,"+100 мс");Assert(Has(w,"100 мс"),prefix+": subtitle delay changes in place");Press(w,Key.Escape);
        var old=seek.Value;seek.Value=37;Flush();Click(w,"Пауза");
        Assert(Visible<Slider>(w).Single(c=>AutomationProperties.GetName(c)=="Позиция просмотра в прототипе").Value==37,prefix+": pause preserves seek position");
        Press(w,Key.Escape);
    }
    [STAThread] static int Main(string[] args)
    {
        var watch=Stopwatch.StartNew();output=Path.GetFullPath(args[0]);Directory.CreateDirectory(output);
        try
        {
            AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=false}).SetupWithoutStarting();
            if(args.Skip(1).Contains("--motion"))return MotionScenario.Run(output);
            if(args.Skip(1).Contains("--cards"))return CardScenario.Run(output);
            string? backend=null;
            foreach(var dark in new[]{false,true})foreach(var (width,height) in new[]{(1360,880),(1024,768),(900,640)})
            {
                Kit.Dark=false;Application.Current!.RequestedThemeVariant=Avalonia.Styling.ThemeVariant.Light;
                Application.Current.Resources["SystemAccentColor"]=((ISolidColorBrush)Kit.Brush("accent")).Color;
                var original=Samples.Films.ToArray();var w=new PrototypeWindow{Width=width,Height=height};w.Show();Flush();
                try
                {
                    if(dark){Click(w,"Сменить тему");Assert(Kit.Dark,"theme changed through virtual mouse");}
                    backend=w.PlatformImpl!.GetType().FullName;
                    Assert(backend!.Contains("Headless"),"virtual window backend: "+backend);
                    var prefix=(dark?"dark":"light")+"-"+width;
                    Assert(Visible<ListBox>(w).Single().Items.Count==6,prefix+": initial library has six fixtures");
                    var initialSeek=Visible<Slider>(w).Single(s=>AutomationProperties.GetName(s)=="Позиция просмотра в прототипе");
                    var elapsed=Visible<TextBlock>(w).Single(t=>t.Name=="TransportElapsed");
                    var duration=Visible<TextBlock>(w).Single(t=>t.Name=="TransportDuration");
                    var seekStart=initialSeek.TranslatePoint(default,w)!.Value.X;
                    var elapsedEnd=elapsed.TranslatePoint(default,w)!.Value.X+elapsed.Bounds.Width;
                    var durationStart=duration.TranslatePoint(default,w)!.Value.X;
                    Assert(seekStart-elapsedEnd>=8&&durationStart-seekStart-initialSeek.Bounds.Width>=8,prefix+": time labels have clearance from seek range");
                    Assert(initialSeek.Bounds.Width>=180,prefix+": seek range remains usable at minimum width");
                    CaptionAlignment(w,prefix);SliderClearance(w,prefix);Save(w,prefix+"-library");LibraryRevision(w,prefix);InspectorClearance(w,prefix);ImportDialog(w,prefix);
                    Click(w,"Свернуть боковую панель");Assert(!Has(w,"Папки Media"),prefix+": sidebar collapses");Save(w,prefix+"-collapsed");
                    Assert(Button(w,"Развернуть боковую панель").Content is Image,prefix+": sidebar toggle is icon only");
                    Assert(!Visible<Button>(w).Any(b=>AutomationProperties.GetName(b) is "Видео" or "Документы" or "Модули" or "Настройки"),prefix+": entire left navigation hidden, no icon rail");
                    Click(w,"Развернуть боковую панель");Assert(Has(w,"Папки Media"),prefix+": sidebar expands again");
                    if(width==1360)
                    {
                        Press(w,Key.K,RawInputModifiers.Control);
                        Assert(w.FocusManager!.GetFocusedElement() is TextBox,prefix+": Ctrl+K focuses search");
                        w.KeyTextInput("Sintel");Flush();Save(w,prefix+"-search");
                        Assert(Visible<ListBox>(w).Single().Items.Count==1&&Visible<ListBox>(w).Single().Items.OfType<ListBoxItem>().Single().Tag is Film{Name:"Sintel"},prefix+": virtual typing filters library");
                        var search=Visible<TextBox>(w).Single(t=>AutomationProperties.GetName(t)=="Поиск в медиатеке");search.Text="Файл отсутствует 987";Flush();
                        Assert(Has(w,"Ничего не найдено"),prefix+": empty result explained");search.Text="";Flush();
                        Click(w,"Загрузки");Click(w,"Приостановить");Assert(Has(w,"Приостановлено"),prefix+": queue paused through virtual mouse");Save(w,prefix+"-queue");Click(w,"Медиатека");
                    }

                    Button(w,"Сведения и название").BringIntoView();Flush();Click(w,"Сведения и название");
                    var title=Visible<TextBox>(w).Single(t=>AutomationProperties.GetName(t)=="Название видео");
                    Assert(title.GetVisualAncestors().OfType<ContentControl>().Any(c=>c.Name=="PropertiesPane"),prefix+": metadata editor stays in right pane");
                    title.Text="Весенняя экспедиция: возвращение в горную долину. Полная версия с комментариями авторов";
                    Click(w,"Сохранить в примере");Flush();Save(w,prefix+"-long-title");
                    var footerTitle=Visible<TextBlock>(w).Single(t=>t.Text==title.Text&&t.TextTrimming==TextTrimming.CharacterEllipsis);
                    var seek=Visible<Slider>(w).Single(s=>AutomationProperties.GetName(s)=="Позиция просмотра в прототипе");
                    var tp=footerTitle.TranslatePoint(default,w)!.Value;var sp=seek.TranslatePoint(default,w)!.Value;
                    Assert(tp.X+footerTitle.Bounds.Width<sp.X,prefix+": long title stays before timeline");
                    Assert(footerTitle.Text==title.Text,prefix+": full title remains accessible");
                    CaptionAlignment(w,prefix+" long title");
                    if(width==1360){w.Height=640;Flush();InspectorClearance(w,prefix+" short long title");Save(w,prefix+"-scrollbar");w.Height=height;Flush();}
                    Player(w,prefix);
                }
                finally{w.Close();Array.Copy(original,Samples.Films,original.Length);Flush();}
            }
            watch.Stop();
            var report=new{passed=true,backend,renderer="Skia",osInputUsed=false,nativeDesktopWindowCreated=false,processId=Environment.ProcessId,
                elapsedMs=watch.ElapsedMilliseconds,layouts=6,checks=checks.Count,results=checks,frames,
                limitations=new[]{"Virtual Avalonia input/layout/rendering; no Windows foreground input or native window.","Does not qualify OS chrome/tray/dragging, Narrator, native video/audio, real torrent/import operations."}};
            File.WriteAllText(Path.Combine(output,"report.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));
            Console.WriteLine($"PASS {checks.Count} checks; {frames.Count} PNG frames; backend={backend}; no OS input");return 0;
        }
        catch(Exception e)
        {
            File.WriteAllText(Path.Combine(output,"report.json"),JsonSerializer.Serialize(new{passed=false,error=e.ToString(),completedChecks=checks,frames},new JsonSerializerOptions{WriteIndented=true}));
            Console.Error.WriteLine(e);return 1;
        }
    }
}
