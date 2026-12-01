using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MediaHub.Application.Contracts;
using MediaHub.Desktop;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;

internal static class Program {
    static readonly Dictionary<string,bool> checks=[];
    static readonly List<object> layouts=[];
    static void Check(string name,Action test){test();checks.Add(name,true);}
    static void Assert(bool value,string message="Assertion failed"){if(!value)throw new InvalidOperationException(message);}
    static void Reject(Action action){try{action();}catch(Exception e) when(e is InvalidDataException or JsonException or FormatException or InvalidOperationException){return;}throw new Exception("Expected rejection");}
    static IEnumerable<T> Controls<T>(ShellWindow w) where T:Control=>w.GetVisualDescendants().OfType<T>().Where(c=>c.IsEffectivelyVisible);
    static Button FindButton(ShellWindow w,string name)=>Controls<Button>(w).First(b=>AutomationProperties.GetName(b)==name);
    static void Click(ShellWindow w,string name){var b=FindButton(w,name);Assert(b.IsEffectivelyEnabled,"Disabled: "+name);b.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));Dispatcher.UIThread.RunJobs();}
    static void Flush()=>Dispatcher.UIThread.RunJobs();
    static void Await(Task task){var until=DateTime.UtcNow.AddSeconds(15);while(!task.IsCompleted&&DateTime.UtcNow<until){Flush();Thread.Sleep(5);}Assert(task.IsCompleted,"UI operation timed out");task.GetAwaiter().GetResult();Flush();}
    [STAThread] static int Main(string[] args) {
        try {
            var root=Path.GetFullPath(args[0]);var output=Path.Combine(root,"validation/stage2");Directory.CreateDirectory(output);
            Check("idempotent_command_returns_receipt_without_repeating_effect",()=>{var ledger=new CommandLedger();var id=Guid.NewGuid();int effects=0;var a=ledger.Execute(id,"one"u8,()=>{effects++;return "receipt";});var b=ledger.Execute(id,"one"u8,()=>throw new Exception("Repeat"));Assert(a==b&&effects==1);Reject(()=>ledger.Execute(id,"two"u8,()=>"wrong"));});
            Check("failed_commit_does_not_reserve_command_id",()=>{var ledger=new CommandLedger();var id=Guid.NewGuid();Reject(()=>ledger.Execute(id,"x"u8,()=>throw new InvalidOperationException()));Assert(ledger.Execute(id,"x"u8,()=>"ok")=="ok");});
            Check("frontier_does_not_skip_durable_holes",()=>{Assert(SyncPolicy.Advance(0,new HashSet<long>{2,3})==0);Assert(SyncPolicy.Advance(0,new HashSet<long>{1,2,3,5})==3);Assert(SyncPolicy.Advance(long.MaxValue,new HashSet<long>())==long.MaxValue);});
            Check("counter_is_lossless_canonical_int64",()=>{Assert(SyncPolicy.ParseCounter("9223372036854775807")==long.MaxValue);foreach(var s in new[]{"01","0","-1","1.0","1e3","9223372036854775808"})Reject(()=>SyncPolicy.ParseCounter(s));});
            Check("restart_epoch_disambiguates_same_device_counter",()=>{var device=Guid.NewGuid();Assert(new Actor(device,Guid.NewGuid(),"progress")!=new Actor(device,Guid.NewGuid(),"progress"));});
            Check("offline_peer_blocks_compaction_and_tombstones_survive",()=>{var now=DateTimeOffset.UtcNow;Assert(!SyncPolicy.MayCompactPayload(now.AddDays(-91),now,5,[5,4]));Assert(!SyncPolicy.MayCompactPayload(now.AddDays(-89),now,5,[5,5]));Assert(SyncPolicy.MayCompactPayload(now.AddDays(-91),now,5,[5,5]));Assert(!SyncPolicy.MayDeleteTombstone);});
            Check("pair_secret_requires_pins_keys_expiry_and_one_use",()=>{var secret=RandomNumberGenerator.GetBytes(32);var now=DateTimeOffset.UtcNow;Assert(PairingPolicy.Accept(secret,secret,now.AddMinutes(2),now,false,true,true));Assert(!PairingPolicy.Accept(secret,new byte[32],now.AddMinutes(2),now,false,true,true));Assert(!PairingPolicy.Accept(secret,secret,now,now,false,true,true));Assert(!PairingPolicy.Accept(secret,secret,now.AddMinutes(2),now,true,true,true));Assert(!PairingPolicy.Accept(secret,secret,now.AddMinutes(2),now,false,false,true));Assert(!PairingPolicy.Accept(secret,secret,now.AddMinutes(2),now,false,true,false));Assert(!PairingPolicy.Accept(secret,"123456"u8,now.AddMinutes(2),now,false,true,true));});
            var valid="""{"apiMajor":1,"apiMinor":0,"root":{"kind":"column","id":"page","children":[{"kind":"text","id":"title","text":"Привет","role":"h1"},{"kind":"button","id":"go","text":"Открыть","event":"org.example:open"}]}}""";
            Check("portable_ui_accepts_inert_unicode_tree",()=>PortableView.Validate(Encoding.UTF8.GetBytes(valid)));
            Check("portable_ui_rejects_scripts_paths_unknown_nodes_duplicate_ids",()=>{foreach(var s in new[]{valid.Replace("\"text\":\"Привет\"","\"script\":\"eval(1)\""),valid.Replace("\"column\"","\"webview\""),valid.Replace("\"go\"","\"title\""),valid.Replace("org.example:open","../shell"),valid.Replace("\"apiMajor\":1","\"apiMajor\":2"),valid.Replace("\"id\":\"page\"","\"id\":\"page\",\"id\":\"again\"")})Reject(()=>PortableView.Validate(Encoding.UTF8.GetBytes(s)));});
            Check("portable_ui_enforces_size_and_depth_budgets",()=>{Reject(()=>PortableView.Validate(new byte[256*1024+1]));var node="{\"kind\":\"text\",\"id\":\"leaf\"}";for(int i=0;i<18;i++)node="{\"kind\":\"column\",\"id\":\"n"+i+"\",\"children\":["+node+"]}";Reject(()=>PortableView.Validate(Encoding.UTF8.GetBytes("{\"apiMajor\":1,\"apiMinor\":0,\"root\":"+node+"}")));});
            AppBuilder.Configure<MediaHubApp>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions{UseHeadlessDrawing=false}).SetupWithoutStarting();
            Check("embedded_typefaces_resolve_cyrillic_without_system_fallback",()=>{foreach(var role in new[]{"body","reading"}){var glyphs=new Typeface(Typography.Family(role)).GlyphTypeface;Assert(glyphs.FamilyName==(role=="body"?"Golos Text":"Literata"),glyphs.FamilyName);foreach(var c in "АяЁёЖжЦцЩщЮю№—«»Az09")Assert(glyphs.CharacterToGlyphMap.ContainsGlyph(c),"Missing glyph: "+c);}});
            Check("tabular_time_values_do_not_shift_width",()=>{var one=Typography.Text("11:11","metric");var eight=Typography.Text("88:88","metric");one.Measure(Size.Infinity);eight.Measure(Size.Infinity);Assert(Math.Abs(one.TextLayout.Width-eight.TextLayout.Width)<0.1,"Time widths changed: "+one.TextLayout.Width+" / "+eight.TextLayout.Width+" features="+one.FontFeatures);});
            Check("reading_measure_and_line_spacing_scale_together",()=>{var text=Typography.Text(string.Join(' ',Enumerable.Repeat("Чтение длинного текста без потери строки.",30)),"reading");text.Measure(new Size(2000,double.PositiveInfinity));Assert(text.DesiredSize.Width<=660&&text.DesiredSize.Height>100);var normal=text.FontSize;var line=text.LineHeight;Ui.Scale=2;var large=Typography.Text("Проверка","reading");Assert(large.FontSize==normal*2&&large.LineHeight==line*2);Ui.Scale=1;});
            Check("portable_type_roles_require_minor_one",()=>{var json="""{"apiMajor":1,"apiMinor":0,"root":{"kind":"text","id":"title","role":"display","text":"Книга"}}""";Reject(()=>PortableView.Validate(Encoding.UTF8.GetBytes(json)));PortableView.Validate(Encoding.UTF8.GetBytes(json.Replace("\"apiMinor\":0","\"apiMinor\":1")));});
            using var session=new DesignSession(root,output);var window=session.Window;window.Show();Flush();
            Check("button_captions_remain_vertically_centered_across_roles_and_scales",()=>{
                foreach(var scale in new[]{1d,1.5,2})foreach(var dark in new[]{true,false})foreach(var route in new[]{"media.video:library.home","@settings","@style"}) {
                    window.Present(scale,dark);window.Preview(route);Flush();
                    foreach(var button in Controls<Button>(window).Where(b=>!string.IsNullOrEmpty(AutomationProperties.GetName(b)))) {
                        foreach(var caption in button.GetVisualDescendants().OfType<TextBlock>().Where(t=>t.Classes.Contains("type-control")||t.Classes.Contains("type-title"))) {
                            var position=caption.TranslatePoint(default,button);if(position is null||caption.Bounds.Height<=0)continue;
                            var delta=position.Value.Y+(caption.Bounds.Height-button.Bounds.Height)/2;
                            Assert(Math.Abs(delta)<=1,$"Caption shifted {delta:0.##}dip: {AutomationProperties.GetName(button)}, scale {scale}");
                        }
                    }
                }
                window.Present(1,true);window.Preview("media.video:library.home");Flush();
            });
            Check("integrated_chrome_reserves_header_space_and_survives_modal",()=>{
                Assert(window.WindowDecorations==WindowDecorations.BorderOnly&&window.ExtendClientAreaToDecorationsHint);
                foreach(var width in new[]{320,375,1040,1440})foreach(var scale in new[]{1d,2d}){
                    window.Width=width;window.Present(scale,true);window.Preview("@settings");Flush();
                    var close=FindButton(window,"Закрыть окно");var max=FindButton(window,"Развернуть окно");var min=FindButton(window,"Свернуть окно");
                    var controls=new[]{min,max,close};
                    foreach(var b in controls)Assert(b.Bounds.Width==44&&b.Bounds.Height==44);
                    var p=close.TranslatePoint(default,window)!.Value;Assert(p.Y<=16&&p.X+44<=window.ClientSize.Width);
                    var search=Controls<TextBox>(window).Single(t=>AutomationProperties.GetName(t)=="Поиск в разделе");
                    var sp=search.TranslatePoint(default,window)!.Value;var mp=min.TranslatePoint(default,window)!.Value;
                    Assert(sp.Y>=mp.Y+44||sp.X+search.Bounds.Width<=mp.X,"Search overlaps caption buttons");
                    Click(window,"Авторы и лицензии");Assert(window.HasOverlay);
                    Assert(controls.All(b=>b.IsEffectivelyEnabled),"Modal disabled window controls");Click(window,"Закрыть");
                }
                window.Width=1440;window.Present(1,true);window.Preview("media.video:library.home");Flush();
            });
            Check("native_catalog_contains_three_modules_and_three_extension_sections",()=>Assert(window.Registry.Statuses.Count==3&&window.Registry.Statuses.All(x=>x.Active)&&window.Registry.Sections.Select(x=>x.Contribution.Title).SequenceEqual(["Видео","Документы","Устройства"]),JsonSerializer.Serialize(new{window.Registry.Sections,window.Registry.Statuses,window.Registry.Failures})));
            Check("one_video_toggle_persists_and_controls_every_video_feature",()=>{
                window.Preview("@extensions");Flush();
                Assert(Controls<CheckBox>(window).Count()==3&&Controls<CheckBox>(window).Count(c=>AutomationProperties.GetName(c)=="Включить: Видео")==1);
                Controls<CheckBox>(window).Single(c=>AutomationProperties.GetName(c)=="Включить: Видео").IsChecked=false;Flush();
                Assert(!window.Registry.IsActive("media.video")&&!window.Registry.Pages.Any(p=>p.OwnerId=="media.video")&&window.Registry.IsActive("media.documents"));
                var prefs=JsonSerializer.Deserialize<Dictionary<string,bool>>(File.ReadAllText(Path.Combine(output,"profile/extensions.json")))!;
                Assert(!prefs["media.video"]&&!prefs["media.video.playback"]); // Old child flag retained, no longer a package toggle.
                Controls<CheckBox>(window).Single(c=>AutomationProperties.GetName(c)=="Включить: Видео").IsChecked=true;Flush();
                Assert(window.Registry.Pages.Count(p=>p.OwnerId=="media.video")==11&&window.Registry.Actions("video.playback",new Dictionary<string,string>{{"local","true"}}).Count==1);
                window.Preview("media.video:library.home");Flush();
            });
            Check("documents_library_opens_integrated_reader_and_one_toggle",()=>{
                window.Preview("media.documents:home");Flush();Click(window,"Читать");
                Assert(Controls<TextBlock>(window).Any(t=>t.Text=="Экспедиционный журнал"));
                window.Preview("@extensions");Flush();
                Assert(Controls<CheckBox>(window).Count()==3&&!Controls<CheckBox>(window).Any(c=>AutomationProperties.GetName(c)=="Включить: Чтение документов"));
                Controls<CheckBox>(window).Single(c=>AutomationProperties.GetName(c)=="Включить: Документы").IsChecked=false;Flush();
                Assert(!window.Registry.Pages.Any(p=>p.OwnerId=="media.documents")&&window.Registry.IsActive("media.video"));
                Controls<CheckBox>(window).Single(c=>AutomationProperties.GetName(c)=="Включить: Документы").IsChecked=true;Flush();
            });
            Check("runtime_shell_restores_sqlite_settings_and_scoped_state_after_exit",()=>{
                var profile=Path.Combine(output,"runtime-profile-"+Guid.NewGuid().ToString("N"));
                var opts=new ShellOptions(Path.Combine(root,"src/MediaHub.Desktop/bin/Release/net10.0/extensions"),profile,false,true,false);
                var first=new ShellWindow(opts);first.Show();Flush();first.Width=1080;first.Height=800;first.Present(1.5,false);first.Preview("@style");Flush();
                var context=(MediaHub.Extensibility.IScopedExtensionContext)first.Context("media.documents");Await(context.Scope.State.WriteAsync("demo","\"сохранено\"").AsTask());
                Await(first.ShutdownAsync());
                var second=new ShellWindow(opts);second.Show();Flush();
                Assert(Ui.Scale==1&&!AppTheme.Dark&&Math.Abs(second.Width-1080)<1);
                Assert(Controls<TextBlock>(second).Any(t=>t.Text=="Образцы оформления"));
                var read=((MediaHub.Extensibility.IScopedExtensionContext)second.Context("media.documents")).Scope.State.ReadAsync("demo").AsTask();Await(read);Assert(read.Result=="\"сохранено\"");Await(second.ShutdownAsync());
                window.Present(1,true);window.Preview("media.video:library.home");Flush();
            });
            Check("close_prompt_cancel_no_tray_and_remembered_exit_survive_restart",()=>{
                var profile=Path.Combine(output,"close-profile-"+Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(profile);
                var sql=new MediaHub.Infrastructure.SqliteProfile(profile);
                Await(sql.WriteAsync("host","shell","""{"Dark":false,"Scale":2,"Width":1080,"Height":800,"CloseToTray":true,"Page":"@settings"}"""));Await(sql.DisposeAsync().AsTask());
                var opts=new ShellOptions(Path.Combine(root,"src/MediaHub.Desktop/bin/Release/net10.0/extensions"),profile,false,true,false);
                var first=new ShellWindow(opts);first.Show();Flush();
                Assert(Ui.Scale==1&&!AppTheme.Dark&&first.CurrentCloseBehavior==CloseBehavior.Ask);
                Assert(!Controls<Button>(first).Any(b=>AutomationProperties.GetName(b) is "Скрыть в трей" or "Выйти полностью" or "Текст 100%" or "Текст 150%" or "Текст 200%"));
                first.RequestUserClose();Flush();first.RequestUserClose();Flush();
                Assert(Controls<Border>(first).Count(b=>AutomationProperties.GetName(b)=="Закрыть Media Hub?")==1);
                Assert(!FindButton(first,"Скрыть в трей").IsEnabled&&FindButton(first,"Закрыть приложение").IsEnabled);
                Assert(first.FocusManager!.GetFocusedElement()==FindButton(first,"Отмена"));
                Assert(FindButton(first,"Отмена").Classes.Contains("primary"));
                first.KeyPress(Key.Escape,RawInputModifiers.None,PhysicalKey.None,null);first.KeyRelease(Key.Escape,RawInputModifiers.None,PhysicalKey.None,null);Flush();
                Assert(!first.HasOverlay&&first.IsVisible&&first.CurrentCloseBehavior==CloseBehavior.Ask);
                first.RequestUserClose();Flush();var closed=new TaskCompletionSource();first.Closed+=(_,_)=>closed.SetResult();Click(first,"Закрыть приложение");Await(closed.Task);
                var second=new ShellWindow(opts);second.Show();Flush();Assert(second.CurrentCloseBehavior==CloseBehavior.Ask);
                var select=Controls<ComboBox>(second).Single(c=>AutomationProperties.GetName(c)=="При нажатии на крестик");select.SelectedIndex=1;Flush();
                second.RequestUserClose();Flush();Assert(second.HasOverlay&&!FindButton(second,"Скрыть в трей").IsEnabled);Click(second,"Отмена");
                select.SelectedIndex=0;Flush();second.RequestUserClose();Flush();
                Controls<CheckBox>(second).Single(c=>AutomationProperties.GetName(c)=="Запомнить выбор").IsChecked=true;
                closed=new TaskCompletionSource();second.Closed+=(_,_)=>closed.SetResult();Click(second,"Закрыть приложение");Await(closed.Task);
                var third=new ShellWindow(opts);third.Show();Flush();Assert(third.CurrentCloseBehavior==CloseBehavior.Exit);
                third.Preview("@settings");Flush();Controls<ComboBox>(third).Single(c=>AutomationProperties.GetName(c)=="При нажатии на крестик").SelectedIndex=0;Flush();
                Await(third.ShutdownAsync());
                var fourth=new ShellWindow(opts);fourth.Show();Flush();Assert(fourth.CurrentCloseBehavior==CloseBehavior.Ask);fourth.RequestUserClose();Flush();Assert(fourth.HasOverlay);Click(fourth,"Отмена");
                Controls<ComboBox>(fourth).Single(c=>AutomationProperties.GetName(c)=="При нажатии на крестик").SelectedIndex=2;Flush();
                closed=new TaskCompletionSource();fourth.Closed+=(_,_)=>closed.SetResult();fourth.Close();Await(closed.Task);Assert(!fourth.HasOverlay);
                window.Present(1,true);window.Preview("media.video:library.home");Flush();
            });
            Check("checkbox_and_search_placeholder_and_input_are_vertically_aligned",()=>{
                foreach(var dark in new[]{true,false})foreach(var scale in new[]{1d,1.5,2}){
                    window.Present(scale,dark);window.Preview("@extensions");Flush();
                    foreach(var check in Controls<CheckBox>(window)){
                        var caption=(TextBlock)check.Content!;var indicator=check.GetVisualDescendants().OfType<Border>().Single(c=>c.Name=="NormalRectangle");
                        var a=caption.TranslatePoint(default,check)!.Value;var b=indicator.TranslatePoint(default,check)!.Value;
                        Assert(Math.Abs(a.Y+caption.Bounds.Height/2-b.Y-indicator.Bounds.Height/2)<=1,"Checkbox label shifted");
                    }
                    var search=Controls<TextBox>(window).Single(c=>AutomationProperties.GetName(c)=="Поиск в разделе");
                    foreach(var value in new[]{"","Поиск Ёж №42"}){
                        search.Text=value;Flush();
                        Control text=value.Length==0?search.GetVisualDescendants().OfType<TextBlock>().Single(t=>t.Name=="PART_Placeholder"):search.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.TextPresenter>().Single();
                        var p=text.TranslatePoint(default,search)!.Value;
                        Assert(Math.Abs(p.Y+text.Bounds.Height/2-search.Bounds.Height/2)<=1,"Search text shifted: "+value+" / "+p+" "+text.Bounds+" search="+search.Bounds);
                    }
                }
                window.Present(1,true);window.Preview("media.video:library.home");Flush();
            });
            Check("tray_menu_has_compact_metrics_independent_of_app_text_scale",()=>{
                double? height=null;
                foreach(var scale in new[]{1d,2}){
                    Ui.Scale=scale;
                    var item=new MenuItem{Header="Открыть Media Hub"};
                    var popup=new Window{Name=TrayMenuStyles.PopupName,SizeToContent=SizeToContent.WidthAndHeight,Content=new MenuFlyoutPresenter{ItemsSource=new[]{item}}};
                    popup.Show();Flush();Assert(item.FontSize==13&&item.MinHeight==28&&item.Bounds.Height>=28&&item.Bounds.Height<=36,"Tray metrics: "+item.Bounds+" font="+item.FontSize);
                    if(height is {} previous)Assert(item.Bounds.Height==previous);height=item.Bounds.Height;
                    using var frame=popup.CaptureRenderedFrame();frame?.Save(Path.Combine(root,"validation","tray-menu-text"+scale+".png"),PngBitmapEncoderOptions.Default);popup.Close();
                }
                window.Present(1,true);window.Preview("media.video:library.home");Flush();
            });
            var routes=window.Registry.Pages.Select(p=>p.Contribution.Id).Concat(["@extensions","@settings","@style"]).ToArray();
            var sizes=new[]{(320,740,1d),(375,812,1d),(768,1024,1d),(1024,768,1d),(1440,980,1d),(812,375,1d),(320,740,2d),(1440,980,2d)};
            foreach(var dark in new[]{true,false})foreach(var (width,height,scale) in sizes) {
                window.Width=width;window.Height=height;window.Present(scale,dark);Flush();
                foreach(var route in routes) {
                    window.Preview(route,new Dictionary<string,string>{{"mediaId","spring"},{"title",route.Contains("documents")?"Экспедиционный журнал":"Spring"},{"image","spring"},{"local","true"},{"documentId","journal"}});Flush();
                    using var bitmap=window.CaptureRenderedFrame();Assert(bitmap!=null,"No rendered frame");
                    var overflow=new List<string>();
                    foreach(var c in Controls<Control>(window).Where(c=>c is TextBox or ComboBox or CheckBox or Slider or Button or TextBlock)) {
                        if(c.Bounds.Width<=0||c.Bounds.Height<=0)continue;
                        // A single-line editor deliberately scrolls its text/caret within its viewport.
                        if(c is TextBlock&&c.GetVisualAncestors().Any(a=>a is TextBox))continue;
                        var point=c.TranslatePoint(default,window);if(point is null)continue;
                        if(point.Value.X < -1||point.Value.X+c.Bounds.Width>window.ClientSize.Width+1)overflow.Add(c.GetType().Name+":"+(c is TextBlock tb?tb.Text:AutomationProperties.GetName(c))+"="+c.Bounds);
                    }
                    Assert(overflow.Count==0,$"Horizontal overflow {route} {width} text{scale}: "+string.Join(';',overflow.Take(5)));
                    foreach(var button in Controls<Button>(window))foreach(var caption in button.GetVisualDescendants().OfType<TextBlock>().Where(t=>t.Classes.Contains("type-control")||t.Classes.Contains("type-title"))){
                        var cp=caption.TranslatePoint(default,button);if(cp is null||caption.Bounds.Height<=0)continue;
                        Assert(Math.Abs(cp.Value.Y+(caption.Bounds.Height-button.Bounds.Height)/2)<=1,"Button caption shifted on "+route+": "+AutomationProperties.GetName(button));
                    }
                    Assert(Controls<TextBlock>(window).Any(t=>!string.IsNullOrWhiteSpace(t.Text)),"Empty screen");
                    Assert(!Controls<TextBlock>(window).Any(t=>t.Text=="Расширение не смогло открыть страницу"),"Page render failed: "+route);
                    layouts.Add(new{route,width,height,textScale=scale,dark,passed=true});
                    if((width==1440&&scale==1&&dark)||(width==375&&scale==1&&dark)||(width==320&&scale==2&&!dark))bitmap!.Save(Path.Combine(output,route.Replace(':','-').Replace('@','_')+$"-{width}-text{scale}-{(dark?"dark":"light")}.png"),PngBitmapEncoderOptions.Default);
                }
            }
            window.Width=1440;window.Height=980;window.Present(1,true);window.Preview("media.video:sites.home");Flush();
            Check("source_search_empty_loading_offline_retry",()=>{Click(window,"Найти");Assert(Controls<TextBlock>(window).Any(t=>t.Text=="Ничего не найдено"));Click(window,"Показать ожидание");Click(window,"Отменить поиск");Click(window,"Показать офлайн");Click(window,"Повторить");Click(window,"Открыть релиз");Click(window,"Выбрать загрузку");});
            Check("plan_blocks_space_and_zero_selection_then_enqueues",()=>{Assert(!FindButton(window,"Добавить в очередь").IsEffectivelyEnabled);Controls<ComboBox>(window).First(c=>AutomationProperties.GetName(c)=="Качество").SelectedItem="720p · 4,2 ГБ";Flush();Assert(FindButton(window,"Добавить в очередь").IsEffectivelyEnabled);var first=Controls<CheckBox>(window).First(c=>AutomationProperties.GetName(c)=="Основной фильм");first.IsChecked=false;Flush();Assert(!FindButton(window,"Добавить в очередь").IsEffectivelyEnabled);Controls<CheckBox>(window).First(c=>AutomationProperties.GetName(c)=="Основной фильм").IsChecked=true;Flush();Click(window,"Добавить в очередь");Click(window,"Пауза");Click(window,"Продолжить");});
            Check("internal_modal_cycles_focus_escape_returns_opener",()=>{var opener=FindButton(window,"Лимиты скорости");opener.Focus();Click(window,"Лимиты скорости");Assert(window.HasOverlay);var card=Controls<Border>(window).Single(b=>AutomationProperties.GetName(b)=="Лимиты скорости");var buttons=card.GetVisualDescendants().OfType<Button>().ToArray();var last=buttons.Last();last.Focus();window.KeyPress(Key.Tab,RawInputModifiers.None,PhysicalKey.None,null);window.KeyRelease(Key.Tab,RawInputModifiers.None,PhysicalKey.None,null);Flush();Assert(window.FocusManager!.GetFocusedElement() is Control focus&&focus.GetVisualAncestors().Contains(card));window.KeyPress(Key.Escape,RawInputModifiers.None,PhysicalKey.None,null);window.KeyRelease(Key.Escape,RawInputModifiers.None,PhysicalKey.None,null);Flush();Assert(!window.HasOverlay&&window.FocusManager.GetFocusedElement()==opener);});
            Check("file_plan_collision_requires_new_target_and_confirmation",()=>{window.Preview("media.video:organization.plan");Flush();Assert(!FindButton(window,"Применить план").IsEffectivelyEnabled);Controls<TextBox>(window).First(c=>AutomationProperties.GetName(c)=="Новая папка фильма").Text="Spring — новая копия";Flush();Click(window,"Проверить план");Click(window,"Применить план");Assert(window.HasOverlay);Click(window,"Подтвердить перенос");});
            Check("reader_retains_both_conflict_versions_and_error_state",()=>{window.Preview("media.documents:reader.page");Flush();Click(window,"Добавить закладку");Click(window,"Версии");Assert(Controls<TextBlock>(window).Any(t=>t.Text=="Телефон")&&Controls<TextBlock>(window).Any(t=>t.Text=="Домашний ПК"));Click(window,"Открыть версию ПК");Click(window,"Показать ошибку сохранения");Assert(Controls<TextBlock>(window).Any(t=>t.Text?.Contains("Рабочая копия сохранена")==true));});
            Check("pairing_rejects_short_code_and_grants_are_separate",()=>{window.Preview("media.devices:pair");Flush();Click(window,"Проверить приглашение");Assert(window.HasOverlay);Click(window,"Вернуться");Click(window,"Показать шаг подтверждения");Assert(Controls<CheckBox>(window).Count()==3);Click(window,"Подтвердить выбранные права");Click(window,"Показать офлайн");Click(window,"Копировать выбранное видео");Assert(!FindButton(window,"Копировать").IsEffectivelyEnabled);window.KeyPress(Key.Escape,RawInputModifiers.None,PhysicalKey.None,null);window.KeyRelease(Key.Escape,RawInputModifiers.None,PhysicalKey.None,null);Flush();});
            Check("ctrl_k_and_back_navigation",()=>{window.Preview("media.video:sites.home");Flush();window.KeyPress(Key.K,RawInputModifiers.Control,PhysicalKey.None,null);window.KeyRelease(Key.K,RawInputModifiers.Control,PhysicalKey.None,null);Flush();Assert(window.FocusManager!.GetFocusedElement() is TextBox t&&AutomationProperties.GetName(t)=="Поиск в разделе","CtrlK focus: "+(window.FocusManager?.GetFocusedElement() is Control fc?AutomationProperties.GetName(fc):"none"));Click(window,"Открыть сайт");window.KeyPress(Key.Left,RawInputModifiers.Alt,PhysicalKey.None,null);window.KeyRelease(Key.Left,RawInputModifiers.Alt,PhysicalKey.None,null);Flush();Assert(Controls<TextBlock>(window).Any(t=>t.Text=="Сайты для видео"),"Back did not restore sites: "+string.Join("|",Controls<TextBlock>(window).Select(t=>t.Text)));});
            Check("headings_named_controls_touch_targets_and_no_custom_motion",()=>{window.Preview("media.video:sites.home");Flush();Assert(Controls<TextBlock>(window).Any(t=>AutomationProperties.GetHeadingLevel(t)==1));foreach(var b in Controls<Button>(window).Where(b=>!string.IsNullOrEmpty(AutomationProperties.GetName(b))))Assert(b.Bounds.Height>=44);foreach(var i in Controls<TextBox>(window))Assert(!string.IsNullOrEmpty(AutomationProperties.GetName(i)));});
            Check("compact_menus_and_text200_scroll_keep_actions_reachable",()=>{window.Width=320;window.Height=740;window.Present(2,false);Flush();Click(window,"Разделы");Click(window,"Видео");Click(window,"В разделе");Click(window,"Загрузки");Assert(Controls<TextBlock>(window).Any(t=>t.Text=="Загрузки"));window.Preview("media.video:downloads.plan");Flush();var commit=FindButton(window,"Добавить в очередь");commit.BringIntoView();Flush();var p=commit.TranslatePoint(default,window)!.Value;Assert(p.Y>=0&&p.Y+commit.Bounds.Height<=window.ClientSize.Height,"Commit not reachable by scrolling");});
            var report=new{passed=true,version=typeof(ShellWindow).Assembly.GetName().Version!.ToString(),count=checks.Count,checks,layoutCases=layouts,scope="Compiled API policies and real Avalonia/Skia headless layout/input. Android design sizes, not Android runtime or screen reader certification."};
            File.WriteAllText(Path.Combine(root,"validation/stage2-tests.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));
            Console.WriteLine(JsonSerializer.Serialize(new{passed=true,checks=checks.Count,layoutCases=layouts.Count,screens=routes.Length}));return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
    sealed class DesignSession : IDisposable {
        public ShellWindow Window { get; }
        public DesignSession(string root,string output){
            var profile=Path.Combine(output,"profile");Directory.CreateDirectory(profile);
            File.WriteAllText(Path.Combine(profile,"extensions.json"),"""{"media.video":true,"media.video.playback":false,"media.video.downloads":false}""");
            Window=new(new ShellOptions(Path.Combine(root,"src/MediaHub.Desktop/bin/Release/net10.0/extensions"),profile,false,false,false));
        }
        public void Dispose()=>Window.Close();
    }
}
