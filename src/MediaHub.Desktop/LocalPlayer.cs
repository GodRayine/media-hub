using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using LibVLCSharp.Shared;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure;
namespace MediaHub.Desktop;

// One host-owned player. All blocking native commands are serialized off the UI thread.
internal sealed partial class LocalPlayer : ContentControl,IAsyncDisposable {
    readonly double textScale=Ui.Scale;readonly bool dark=AppTheme.Dark;
    internal bool MatchesStyle=>textScale==Ui.Scale&&dark==AppTheme.Dark;
    readonly Guid video;
    readonly VideoLibrary library;
    readonly PlaybackBookmarks bookmarks;
    readonly IManagedCapabilityScope scope;
    readonly SemaphoreSlim commands=new(1,1);
    readonly CancellationTokenSource lifetime;
    readonly Task predecessor;
    readonly VideoSurface? surface;
    readonly TextBlock status=Ui.Text("Нажмите «Воспроизвести», чтобы открыть локальное видео.","status");
    readonly TextBlock clock=Ui.Text("0:00 / 0:00","metric");
    readonly TextBlock title=Ui.Text("Просмотр видео","display");
    readonly Slider position=new(){Minimum=0,Maximum=1,MinHeight=44};
    readonly Button play;
    readonly Control playerHeader;
    readonly Slider volume;
    int unmutedVolume=80;
    readonly DispatcherTimer timer;
    LibVLC? vlc;MediaPlayer? player;Media? media;PlaybackFile? file;
    int desiredVolume=80;
    long duration,lastPosition,resume;DateTime saved=DateTime.MinValue;
    bool busy,dragging,ticking,ended,disposed,watched,completionHandled;
    Task? disposal;
    internal bool Disposed=>disposed;
    internal Guid Video=>video;
    internal bool Current=>scope.IsCurrent&&!disposed;
    internal long PositionMs=>lastPosition;
    internal string StatusText=>status.Text??"";
    internal LocalPlayer(Guid video,VideoLibrary library,SqliteProfile profile,IManagedCapabilityScope scope,Action back,bool native,Task predecessor,Action<Guid> next,Action fullscreen,Func<Task<string?>> subtitle,bool autoAdvance,Action<bool> setAutoAdvance){
        this.video=video;this.library=library;bookmarks=new(profile);this.scope=scope;this.predecessor=predecessor;
        lifetime=CancellationTokenSource.CreateLinkedTokenSource(scope.Stopping);
        if(native&&OperatingSystem.IsWindows())surface=new(){Height=300};
        AutomationProperties.SetName(position,"Позиция видео");
        play=Ui.Button("Воспроизвести",()=>Run(ToggleAsync),"primary");
        volume=new Slider{Minimum=0,Maximum=100,Value=80,MinHeight=44,Width=160};AutomationProperties.SetName(volume,"Громкость");
        volume.ValueChanged+=(_,_)=>desiredVolume=(int)volume.Value;
        position.AddHandler(PointerPressedEvent,(_,_)=>dragging=true,Avalonia.Interactivity.RoutingStrategies.Tunnel);
        position.AddHandler(PointerReleasedEvent,(_,_)=>{dragging=false;SeekFromControl();},Avalonia.Interactivity.RoutingStrategies.Bubble,handledEventsToo:true);
        position.KeyUp+=(_,e)=>{if(e.Key is Key.Left or Key.Right or Key.Home or Key.End)SeekFromControl();};
        var placeholder=Ui.Text("Видеоповерхность доступна в Windows-приложении.","muted");
        var viewport=new Border{Child=(Control?)surface??placeholder,Background=Avalonia.Media.Brushes.Black,MinHeight=160};
        playerHeader=Ui.Column(12,Ui.Button("В медиатеку",back,"flat"),title);
        var controls=Ui.Column(12,status,clock,position,
            Ui.Row(play,Ui.Button("Назад 10 с",()=>Run(()=>SeekAsync(lastPosition-10000))),Ui.Button("Вперёд 10 с",()=>Run(()=>SeekAsync(lastPosition+10000))),Ui.Button("С начала",()=>Run(()=>SeekAsync(0)))),
            Ui.Row(Ui.Text("Громкость","label"),volume),Advanced(next,fullscreen,subtitle),Ui.Text("Пробел / K — пауза · ← → — 10 с · M — без звука · F / F11 — весь экран · Esc — вернуться.","muted"));
        autoNext.IsChecked=autoAdvance;autoNext.IsCheckedChanged+=(_,_)=>setAutoAdvance(autoNext.IsChecked==true);
        var layout=new Grid{RowDefinitions=new RowDefinitions("Auto,Auto,*")};playerHeader.Margin=new Thickness(0,0,0,12);layout.Children.Add(playerHeader);
        Grid.SetRow(viewport,1);layout.Children.Add(viewport);
        var controlScroll=new ScrollViewer{Content=controls,Margin=new Thickness(0,12,0,0),HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};Grid.SetRow(controlScroll,2);layout.Children.Add(controlScroll);Content=layout;
        timer=new DispatcherTimer(TimeSpan.FromMilliseconds(500),DispatcherPriority.Background,async(_,_)=>await TickAsync());
        AttachedToVisualTree+=(_,_)=>{timer.Start();if(surface!=null)surface.MediaPlayer=player;if(!infoLoaded){infoLoaded=true;_ =scope.RunAsync(async ct=>{var nextVideo=await library.NextPlaybackAsync(video,ct);await Dispatcher.UIThread.InvokeAsync(()=>SetNext(nextVideo));});}};
        DetachedFromVisualTree+=(_,_)=>{timer.Stop();if(surface!=null)surface.MediaPlayer=null;};
        scope.Own(this);
    }
    internal void Fit(double width,double height){foreach(var button in this.GetLogicalDescendants().OfType<Button>())button.MaxWidth=width;foreach(var combo in this.GetLogicalDescendants().OfType<ComboBox>())combo.MaxWidth=width;if(surface!=null)surface.Height=Math.Clamp(Math.Min(width*9/16,height*(Fullscreen ? .62 : .32)),160,Fullscreen?1200:480);}
    internal void SurfaceVisible(bool visible){if(surface!=null)surface.IsVisible=visible;}
    void SeekFromControl(){var target=(long)position.Value;Run(()=>SeekAsync(target));}
    void Run(Func<Task> action){if(disposed||busy||!scope.IsCurrent)return;busy=true;play.IsEnabled=false;_ =scope.RunAsync(async _=>{
        try{await action();}catch(OperationCanceledException){}catch(Exception e)when(e is not OutOfMemoryException){await ErrorAsync("Не удалось воспроизвести видео. Проверьте файл и повторите попытку.",e);}
        finally{await Dispatcher.UIThread.InvokeAsync(()=>{busy=false;play.IsEnabled=!disposed;});}
    });}
    void SetPlayCaption(string text){play.Content=text;AutomationProperties.SetName(play,text);ToolTip.SetTip(play,text);}
    async Task ErrorAsync(string message,Exception? error=null){
        if(error!=null)await libraryProfileRecord(error);
        await Dispatcher.UIThread.InvokeAsync(()=>{status.Text=message;SetPlayCaption("Повторить воспроизведение");});
    }
    Func<Exception,Task> libraryProfileRecord= _=>Task.CompletedTask;
    internal void Diagnostics(Func<Exception,Task> record)=>libraryProfileRecord=record;
    async Task<bool> InitializeAsync(){
        await predecessor;var result=await library.ResolvePlaybackAsync(video,lifetime.Token);
        if(!result.Success){await ErrorAsync(result.Error!.Message);return false;}
        file=result.Value!;var bookmark=await bookmarks.ReadAsync(video,file.Hash,lifetime.Token);watched=bookmark?.Completed??false;resume=bookmark is {Completed:false}?bookmark.PositionMs:0;
        // Only the private, packaged native runtime is loaded. Never depend on installed VLC.
        try{await Task.Run(()=>{var path=Path.Combine(AppContext.BaseDirectory,"libvlc","win-x64");if(!File.Exists(Path.Combine(path,"libvlc.dll")))throw new DllNotFoundException("Bundled libVLC missing");Core.Initialize(path);vlc=new LibVLC("--ignore-config","--no-video-title-show","--no-media-library","--no-snapshot-preview");player=new MediaPlayer(vlc){Volume=desiredVolume,EnableKeyInput=false,EnableMouseInput=false};media=new Media(vlc,file.Path,FromType.FromPath);},lifetime.Token);
        }catch{await ReleaseNativeAsync();throw;}
        await Dispatcher.UIThread.InvokeAsync(()=>{title.Text=file.Title;if(surface!=null)surface.MediaPlayer=player;});return true;
    }
    async Task ToggleAsync(){
        await commands.WaitAsync(lifetime.Token);try{
            await Dispatcher.UIThread.InvokeAsync(()=>status.Text="Открываем видео…");
            if(surface==null){await ErrorAsync("Воспроизведение доступно в Windows-приложении.");return;}
            bool restart=player!=null&&player.State is VLCState.Ended or VLCState.Error or VLCState.Stopped;
            if(restart){await Dispatcher.UIThread.InvokeAsync(()=>{if(surface!=null)surface.MediaPlayer=null;});await ReleaseNativeAsync();duration=0;lastPosition=0;ended=false;completionHandled=false;}
            if(player==null&&!await InitializeAsync())return;
            if(restart)resume=0;
            await Task.Run(()=>{if(player!.IsPlaying)player.SetPause(true);else if(player.State==VLCState.Paused)player.SetPause(false);else{ended=false;if(!player.Play(media!))throw new IOException("libVLC rejected playback");}},lifetime.Token);
            await SaveAsync();
        }finally{commands.Release();}
    }
    internal async Task PauseAsync(){
        if(disposed)return;await commands.WaitAsync();try{if(player!=null){await Task.Run(()=>player.SetPause(true));if(player.Time>=0)lastPosition=player.Time;await SaveAsync();}}finally{commands.Release();}
    }
    internal async Task SeekAsync(long value){
        if(disposed)return;await commands.WaitAsync(lifetime.Token);try{if(player==null||duration<=0)return;value=Math.Clamp(value,0,Math.Max(0,duration-1));await Task.Run(()=>{if(!player.IsSeekable)throw new IOException("Video is not seekable");player.Time=value;},lifetime.Token);lastPosition=value;ended=false;resume=0;await SaveAsync();}finally{commands.Release();}
    }
    async Task SaveAsync(){if(file==null||duration<=0)return;await bookmarks.SaveAsync(video,new(file.Hash,Math.Clamp(lastPosition,0,duration),duration,watched||ended));saved=DateTime.UtcNow;}
    async Task TickAsync(){
        if(ticking||disposed||player==null||busy)return;ticking=true;
        try{
            await commands.WaitAsync(lifetime.Token);try{
                var sample=await Task.Run(()=>{if(player.Volume!=desiredVolume)player.Volume=desiredVolume;return (player.State,player.Time,player.Length,player.IsPlaying,player.IsSeekable);},lifetime.Token);
                if(sample.Length>0)duration=sample.Length;
                if(resume>0&&sample.IsSeekable&&sample.State is VLCState.Playing or VLCState.Paused){player.Time=Math.Min(resume,Math.Max(0,duration-1));lastPosition=resume;resume=0;}
                else if(sample.Time>=0&&sample.State is VLCState.Playing or VLCState.Paused)lastPosition=sample.Time;
                if(sample.State==VLCState.Ended&&duration>0&&!completionHandled){lastPosition=duration;ended=true;watched=true;}
                if(sample.State is VLCState.Playing or VLCState.Paused)await UpdateAdvancedAsync();
                watchedButton.IsEnabled=file!=null&&duration>0;watchedButton.Content=watched?"Отметить непросмотренным":"Отметить просмотренным";AutomationProperties.SetName(watchedButton,watchedButton.Content.ToString());
                bool unreadable=sample.State==VLCState.Error||sample.State==VLCState.Ended&&duration<=0;
                status.Text=unreadable?"Не удалось декодировать видео. Проверьте файл или выберите другое видео.":sample.State switch{VLCState.Error=>"Не удалось декодировать видео. Проверьте файл или выберите другое видео.",VLCState.Ended=>"Просмотр завершён.",VLCState.Paused=>"Пауза",VLCState.Playing=>"Воспроизведение",_=>"Открываем видео…"};
                SetPlayCaption(unreadable?"Повторить воспроизведение":sample.IsPlaying?"Пауза":sample.State==VLCState.Ended?"Воспроизвести снова":"Воспроизвести");
                clock.Text=Time(lastPosition)+" / "+Time(duration);
                position.Maximum=Math.Max(1,duration);if(!dragging)position.Value=lastPosition;position.IsEnabled=sample.IsSeekable;
                if(duration>0&&(ended&&saved==DateTime.MinValue||DateTime.UtcNow-saved>TimeSpan.FromSeconds(5)))await SaveAsync();
                if(ended&&!completionHandled){completionHandled=true;await SaveAsync();if(autoNext.IsChecked==true&&nextVideo!=null)Dispatcher.UIThread.Post(()=>GoNext());}
            }finally{commands.Release();}
        }catch(OperationCanceledException){}catch(Exception e)when(e is not OutOfMemoryException){await ErrorAsync("Не удалось сохранить позицию или обновить состояние плеера.",e);}finally{ticking=false;}
    }
    static string Time(long ms){var t=TimeSpan.FromMilliseconds(Math.Max(0,ms));return t.TotalHours>=1?$"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}":$"{(int)t.TotalMinutes}:{t.Seconds:00}";}
    async Task ReleaseNativeAsync(){await Task.Run(()=>{try{player?.Stop();}finally{media?.Dispose();player?.Dispose();vlc?.Dispose();media=null;player=null;vlc=null;}});}
    public ValueTask DisposeAsync()=>new(disposal??=DisposeCoreAsync());
    async Task DisposeCoreAsync(){
        if(disposed)return;disposed=true;lifetime.Cancel();
        await Dispatcher.UIThread.InvokeAsync(()=>{timer.Stop();if(surface!=null)surface.MediaPlayer=null;});
        await commands.WaitAsync();try{if(player?.Time>=0&&!ended)lastPosition=player.Time;try{await SaveAsync();}finally{await ReleaseNativeAsync();}}finally{commands.Release();lifetime.Dispose();}
    }
}

// The native child contains pixels, not controls. Expose one named display surface;
// all actionable controls are native Avalonia peers outside the HWND.
internal sealed class VideoSurface : LibVLCSharp.Avalonia.VideoView {
    public VideoSurface(){AutomationProperties.SetName(this,"Изображение видео");}
    protected override Avalonia.Automation.Peers.AutomationPeer OnCreateAutomationPeer()=>new Avalonia.Automation.Peers.ControlAutomationPeer(this);
}
