using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using Avalonia.Threading;
using MediaHub.Infrastructure;
using System.Text.Json;
using System.Text.Json.Serialization;
namespace MediaHub.Desktop;

[JsonConverter(typeof(JsonStringEnumConverter<CloseBehavior>))]
internal enum CloseBehavior { Ask, Hide, Exit }
// Old Scale/CloseToTray JSON fields are ignored. Existing theme/page/size survive;
// the first close after upgrading asks for the new explicit preference.
sealed record ShellState(bool Dark=true,double Width=1440,double Height=980,string Page="",Dictionary<string,string>? Arguments=null,CloseBehavior CloseBehavior=CloseBehavior.Ask,bool ReducedMotion=false,bool SidebarCollapsed=false,bool Details=true);

public sealed partial class ShellWindow {
    SqliteProfile? profileStore;
    PeerWorkspace? peers;
    ShellState savedState=new();
    DispatcherTimer? saveTimer;
    TrayIcon? tray;
    bool shuttingDown,allowClose,extensionBusy,closePromptOpen,resolvingClose,servicesInitialized;
    Task? shutdownTask;
    internal bool HasTray=>tray!=null;
    void InitializeProfile(){
        if(!options.ManagedLifetime)return;
        profileStore=new(options.ProfileRoot);
        var legacy=Path.Combine(AppContext.BaseDirectory,"profile/extensions.json");var current=Path.Combine(options.ProfileRoot,"extensions.json");
        if(Path.GetFullPath(options.ProfileRoot)==Path.GetFullPath(LaunchOptions.DefaultProfile)&&!File.Exists(current)&&File.Exists(legacy)&&new FileInfo(legacy).Length<=256*1024)File.Copy(legacy,current);
        var json=profileStore.ReadAsync("host","shell").GetAwaiter().GetResult();
        if(json!=null)try{savedState=JsonSerializer.Deserialize<ShellState>(json)??new();}catch(JsonException){_ = profileStore.RecordAsync("settings.invalid");}
        var restored=profileStore.ReadAsync("host","restore-notice").GetAwaiter().GetResult();
        if(restored!=null)try{if(JsonSerializer.Deserialize<string>(restored) is {} message){notice=message;profileStore.WriteAsync("host","restore-notice","null").GetAwaiter().GetResult();}}catch(JsonException){_ =profileStore.RecordAsync("restore.notice-invalid");}
        if(profileStore.RecoveredProfileRestore&&notice.Length==0)notice="Прерванное восстановление завершено безопасно. Сохранённый профиль открыт.";
    }
    void RestoreUiState(){
        if(profileStore==null)return;
        Width=double.IsFinite(savedState.Width)?Math.Clamp(savedState.Width,900,3840):1440;
        Height=double.IsFinite(savedState.Height)?Math.Clamp(savedState.Height,620,2160):980;
        Ui.Scale=1;Motion.Reduced=savedState.ReducedMotion;sidebarCollapsed=savedState.SidebarCollapsed;libraryDetails=savedState.Details;
        if(!Enum.IsDefined(savedState.CloseBehavior))savedState=savedState with{CloseBehavior=CloseBehavior.Ask};
        AppTheme.Apply(savedState.Dark);FontSize=Typography.Size("body");compact=Width<1040||Ui.Scale>1.5;
        if(savedState.Page is "@settings" or "@style" or "@extensions"||Registry.Pages.Any(p=>p.Contribution.Id==savedState.Page)){
            pageId=savedState.Page;arguments=savedState.Arguments??new Dictionary<string,string>();
        }
        else if(savedState.Page.Length>0&&!savedState.Page.StartsWith('@'))deferredPackageRoute=(savedState.Page,new Dictionary<string,string>(savedState.Arguments??new()));
        if(profileStore.RecoveredUncleanShutdown)notice="Предыдущее завершение было некорректным. Целостность профиля проверена.";
    }
    ShellState SnapshotState()=>new(AppTheme.Dark,WindowState==WindowState.Normal?Width:savedState.Width,WindowState==WindowState.Normal?Height:savedState.Height,pageId,new(arguments),savedState.CloseBehavior,Motion.Reduced,sidebarCollapsed,libraryDetails);
    void ScheduleSave(){
        if(profileStore==null||shuttingDown)return;
        saveTimer??=new DispatcherTimer(TimeSpan.FromMilliseconds(350),DispatcherPriority.Background,async(_,_)=>{saveTimer?.Stop();await GuardAsync(SaveStateAsync);});
        saveTimer.Stop();saveTimer.Start();
    }
    async Task SaveStateAsync(){if(profileStore==null)return;var snapshot=SnapshotState();savedState=snapshot;await profileStore.WriteAsync("host","shell",JsonSerializer.Serialize(snapshot));}
    async Task InitializeServicesAsync(){
        if(servicesInitialized)return;
        servicesInitialized=true;
        if(profileStore!=null){
            downloads=await MediaHub.Infrastructure.Downloads.DownloadManager.OpenAsync(profileStore);
            mediaDirectory=new(options.MediaRoot??Path.Combine(AppContext.BaseDirectory,"Media"),downloads);
            mediaImports=new(mediaDirectory,profileStore);
            videoLibrary=await MediaHub.Infrastructure.VideoLibrary.OpenAsync(profileStore,mediaDirectory,downloads,mediaImports);
            videoLibrary.ValidateCover=ValidCover;videoLibrary.Start();
            documents=new(profileStore,Path.Combine(Path.GetDirectoryName(Path.GetFullPath(options.MediaRoot??Path.Combine(AppContext.BaseDirectory,"Media")))!,"Documents"));
            documents.Diagnostic=error=>_ =profileStore.RecordAsync("documents.failed",error);
            peers=new(profileStore,async ct=>await DesktopPeerIdentity.OpenAsync(options.ProfileRoot,ct:ct),Environment.MachineName,new(videoLibrary,mediaDirectory,documents,downloads));
            await peers.ReadAsync(default);
            peers.Changed+=PeerChanged;await ApplyPeerThemeAsync();
        }
        var failedPackages=await InitializePackagesAsync();
        await Registry.StartAsync();await CompletePackagesBootAsync(failedPackages);
        if(options.EnableTray&&(OperatingSystem.IsWindows()||OperatingSystem.IsLinux()))CreateTray();
        if(profileStore!=null)await profileStore.RecordAsync(profileStore.RecoveredUncleanShutdown?"host.recovered":"host.started");
        BuildShell();WriteRuntimeReport();
        if(LaunchOptions.ExitAfterStartup){await Dispatcher.UIThread.InvokeAsync(SaveSnapshot,DispatcherPriority.Background);await ShutdownAsync();}
    }
    void CreateTray(){
        if(tray!=null)return;
        using var stream=AssetLoader.Open(new Uri("avares://MediaHub.Desktop/Assets/tray.ico"));
        var menu=new NativeMenu();
        var show=new NativeMenuItem{Header="Открыть Media Hub"};show.Click+=(_,_)=>RestoreFromTray();menu.Items.Add(show);
        var settings=new NativeMenuItem{Header="Настройки"};settings.Click+=(_,_)=>{RestoreFromTray();HostPage("@settings");};menu.Items.Add(settings);
        menu.Items.Add(new NativeMenuItemSeparator());var exit=new NativeMenuItem{Header="Выйти полностью"};exit.Click+=async(_,_)=>await ShutdownAsync();menu.Items.Add(exit);
        tray=new TrayIcon{Icon=new WindowIcon(stream),ToolTipText="Media Hub",Menu=menu,IsVisible=true};tray.Clicked+=(_,_)=>RestoreFromTray();
        Avalonia.Application.Current!.SetValue(TrayIcon.IconsProperty,new TrayIcons{tray});
    }
    void RestoreFromTray(){if(shuttingDown)return;Show();if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;Activate();}
    void HideToTray(){if(tray==null){Notify("Трей недоступен. Окно остаётся открытым.");return;}ScheduleSave();Hide();}
    void OnClosing(object? sender,WindowClosingEventArgs e){
        if(!options.ManagedLifetime||allowClose)return;
        e.Cancel=true;
        if(shuttingDown||resolvingClose)return;
        if(e.CloseReason is WindowCloseReason.OSShutdown or WindowCloseReason.ApplicationShutdown){_ = ShutdownAsync();return;}
        RequestUserClose();
    }
    internal CloseBehavior CurrentCloseBehavior=>savedState.CloseBehavior;
    internal void RequestUserClose(){
        if(shuttingDown||resolvingClose||closePromptOpen)return;
        if(savedState.CloseBehavior==CloseBehavior.Exit){_ = ShutdownAsync();return;}
        if(savedState.CloseBehavior==CloseBehavior.Hide&&tray!=null){HideToTray();return;}
        var remember=Ui.Check("Запомнить выбор");
        var hide=Ui.Button("Скрыть в трей",()=>_ = GuardAsync(()=>ChooseCloseAsync(CloseBehavior.Hide,remember.IsChecked==true)));hide.IsEnabled=tray!=null;
        ShowOverlay("Закрыть Media Hub?",Ui.Column(16,
            Ui.Text("Закрыть приложение полностью или скрыть его в трей?"),
            Ui.Text(tray!=null?"Скрытое окно можно вернуть через значок Media Hub. Полное закрытие завершает фоновые операции и сохраняет состояние.":"Трей недоступен. Можно закрыть приложение полностью или отменить закрытие.","muted"),
            remember,Ui.Row(hide,Ui.Button("Закрыть приложение",()=>_ = GuardAsync(()=>ChooseCloseAsync(CloseBehavior.Exit,remember.IsChecked==true))))),"Отмена","primary");
        closePromptOpen=true;
    }
    async Task ChooseCloseAsync(CloseBehavior behavior,bool remember){
        if(resolvingClose||shuttingDown)return;
        if(behavior==CloseBehavior.Hide&&tray==null)return;
        resolvingClose=true;
        try{
            if(remember){var previous=savedState;savedState=savedState with{CloseBehavior=behavior};try{await SaveStateAsync();}catch{savedState=previous;throw;}}
            CloseOverlay();
            if(behavior==CloseBehavior.Hide)HideToTray();else await ShutdownAsync();
        }finally{resolvingClose=false;}
    }
    internal Task ShutdownAsync()=>shutdownTask??=ShutdownCoreAsync();
    async Task ShutdownCoreAsync(){
        if(shuttingDown)return;shuttingDown=true;saveTimer?.Stop();int exitCode=0;
        try{
            if(documentReader!=null){await documentReader.DisposeAsync();documentReader=null;}
            await Registry.StopAllAsync();
            if(peers!=null){await peers.DisposeAsync();peers=null;}
            if(documents!=null){await documents.DisposeAsync();documents=null;}
            if(localPlayer!=null){await localPlayer.DisposeAsync();localPlayer=null;}
            await playerRelease;
            if(videoLibrary!=null){await videoLibrary.DisposeAsync();videoLibrary=null;}
            if(downloads!=null){await downloads.DisposeAsync();downloads=null;}
            if(profileStore!=null){await SaveStateAsync().WaitAsync(TimeSpan.FromSeconds(10));await profileStore.RecordAsync(Registry.RestartRequired?"host.exit.restart-required":"host.exit");}
            if(Registry.RestartRequired)exitCode=2;
        }catch(Exception error)when(error is not OutOfMemoryException){exitCode=1;if(profileStore!=null)try{await profileStore.RecordAsync("host.shutdown-failed",error);}catch(Exception){} }
        finally{
            tray?.Dispose();tray=null;Registry.Dispose();if(!Registry.RestartRequired)loader.Dispose();packages?.Dispose();packages=null;
            if(profileStore!=null)try{await profileStore.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));}catch(Exception){exitCode=2;}
            if(LaunchOptions.ReportPath!=null){
                var report=new{passed=exitCode==0,version=LaunchOptions.Version,ui=true,exitCode,profile=options.ProfileRoot,restored=savedState,runtimeDirectory=System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory()};
                try{Directory.CreateDirectory(Path.GetDirectoryName(LaunchOptions.ReportPath)!);await File.WriteAllTextAsync(LaunchOptions.ReportPath,JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));}catch(Exception){exitCode=2;}
            }
            allowClose=true;Close();
            if(Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)lifetime.Shutdown(exitCode);
        }
    }
    async Task<string> ReportErrorAsync(string code,Exception error){
        if(profileStore==null)return Guid.NewGuid().ToString("N");
        try{return await profileStore.RecordAsync(code,error);}catch(Exception){return Guid.NewGuid().ToString("N");}
    }
    async Task ShowFailureAsync(Exception error){var id=await ReportErrorAsync("ui.operation-failed",error);if(!shuttingDown)ShowOverlay("Не удалось выполнить действие",Ui.Text("Повторите попытку. Код ошибки: "+id));}
    async Task GuardAsync(Func<Task> action){try{await action();}catch(Exception error)when(error is not OutOfMemoryException){await ShowFailureAsync(error);}}
    async Task SetExtensionAsync(string id,bool enabled){
        if(extensionBusy||shuttingDown)return;
        if(!options.ManagedLifetime){Registry.SetEnabled(id,enabled);preferences.Enabled[id]=enabled;preferences.Save();WriteRuntimeReport();return;}
        extensionBusy=true;BuildShell();
        try{
            var existed=preferences.Enabled.TryGetValue(id,out var previous);preferences.Enabled[id]=enabled;
            try{await Task.Run(preferences.Save);}catch{if(existed)preferences.Enabled[id]=previous;else preferences.Enabled.Remove(id);throw;}
            await Registry.SetEnabledAsync(id,enabled);WriteRuntimeReport();
        }finally{extensionBusy=false;BuildShell();}
    }
    Control RuntimeSettings(){
        string[] labels=["Каждый раз спрашивать","Скрывать в трей","Закрывать приложение"];
        var behavior=new ComboBox{ItemsSource=labels,SelectedIndex=(int)savedState.CloseBehavior,FontSize=Typography.Size("input"),HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Stretch};
        Avalonia.Automation.AutomationProperties.SetName(behavior,"При нажатии на крестик");
        behavior.SelectionChanged+=(_,_)=>{if(behavior.SelectedIndex is >=0 and <=2){savedState=savedState with{CloseBehavior=(CloseBehavior)behavior.SelectedIndex};ScheduleSave();}};
        return Ui.Column(16,Ui.Text("Работа приложения","h2"),Ui.Column(8,Ui.Text("При нажатии на крестик","label"),behavior),
            Ui.Text("Здесь можно изменить запомненный выбор. Полный выход также доступен в меню значка Media Hub в трее.","muted"),
            Ui.Button("Диагностика",()=>_ = GuardAsync(ShowDiagnosticsAsync)),
            Ui.Button("Резервная копия базы",()=>_ = GuardAsync(async()=>{if(profileStore==null)return;string path=await profileStore.BackupAsync();Notify("Копия базы сохранена: "+path); })),
            Ui.Text("Копия базы сохраняет каталог, настройки и отметки. Media, Documents и весь профиль резервируются отдельно; инструкция входит в поставку.","supporting"));
    }
    async Task ShowDiagnosticsAsync(){
        var entries=profileStore==null?[]:await profileStore.DiagnosticsAsync();
        ShowOverlay("Диагностика",Ui.Column(12,Ui.Text("Версия"+LaunchOptions.Version+" · профиль SQLite · схема"+SqliteProfile.SchemaVersion,"label"),
            Ui.Text("Состояние расширений","h2"),Ui.Column(8,Registry.Lifecycle.Select(s=>(Control)Ui.Text(s.Id+" · "+s.Phase+" · "+s.Generation,"small")).ToArray()),
            Ui.Text("Последние события","h2"),Ui.Column(8,entries.Select(e=>(Control)Ui.Text(e.Time+" · "+e.Code+" · "+e.Correlation,"small")).ToArray())));
    }
}
