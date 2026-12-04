using Avalonia;
using Avalonia.Android;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Platform;
using Avalonia.Threading;
using LibVLCSharp.Shared;
using LibVLCSharp.Shared.Structures;
using MediaHub.Application.Contracts;
using MediaHub.Desktop;
using MediaHub.Infrastructure;
namespace MediaHub.Android;

sealed class MobileVideoSurface:NativeControlHost {
    LibVLCSharp.Platforms.Android.VideoView? view;global::Android.Widget.FrameLayout? container;MediaPlayer? player;
    internal Action? SurfaceTapped;
    internal MediaPlayer? Player {set{player=value;if(view!=null){view.MediaPlayer=value;view.TriggerLayoutChangeListener();}}}
    internal void KeepAwake(bool value){if(view!=null)view.KeepScreenOn=value;}
    protected override IPlatformHandle CreateNativeControlCore(IPlatformHandle parent){
        var context=(parent as AndroidViewControlHandle)?.View.Context??global::Android.App.Application.Context;
        container=new(context);container.SetClipChildren(true);container.SetClipToPadding(true);
        view=new(context){Clickable=true,ContentDescription="Видео. Нажмите, чтобы показать или скрыть управление.",LayoutParameters=new global::Android.Widget.FrameLayout.LayoutParams(-1,-1)};
        // Keep the existing fitted native surface and shared Avalonia chrome.
        view.SetZOrderMediaOverlay(true);view.MediaPlayer=player;view.Click+=(_,_)=>SurfaceTapped?.Invoke();container.AddView(view);view.Post(()=>view?.TriggerLayoutChangeListener());return new AndroidViewControlHandle(container);
    }
    protected override void DestroyNativeControlCore(IPlatformHandle handle){if(view!=null){view.MediaPlayer=null;view.KeepScreenOn=false;view.Dispose();view=null;}container?.Dispose();container=null;base.DestroyNativeControlCore(handle);}
}

// Paths are resolved only through the host's verified catalog. Native commands
// and disposal share a gate; UI callbacks never run while a native call blocks.
sealed class MobilePlayer:UserControl,IAsyncDisposable {
    readonly MobileRuntime runtime;readonly IManagedCapabilityScope scope;
    readonly PeerPlaybackSource? remote;PeerRemoteAssetStream? remoteStream;PeerMediaInput? remoteInput;
    internal Guid? RemotePeer=>remote?.Peer;
    readonly CancellationTokenSource stop;readonly SemaphoreSlim gate=new(1,1);
    readonly PlaybackBookmarks bookmarks;readonly Action back;readonly Action<Guid> open;
    readonly MobileAudioFocus audioFocus;
    readonly Action<string,Control> dialog;readonly Action close;
    readonly MobileVideoSurface surface=new();readonly Grid layout=new(){RowDefinitions=new("Auto,*,Auto")};
    readonly ContentControl header=new(),controls=new();readonly TextBlock title=Ui.Text("Видео","section"),status=Ui.Text("","status"),clock=Ui.Text("0:00 / 0:00","caption");
    readonly Slider seek=new(){Minimum=0,Maximum=1,MinHeight=48,Height=48,VerticalAlignment=VerticalAlignment.Center};readonly Button play;
    readonly DispatcherTimer timer;LibVLC? vlc;MediaPlayer? player;Media? media;PlaybackFile? file;
    LibraryVideo[] queue=[];long position,duration,resume;DateTime saved=DateTime.MinValue;
    bool disposed,ticking,dragging,completed,chrome=true,obscured,shownPlaying;int volume=80;Task? disposal;
    DateTime lastInteraction=DateTime.UtcNow;
    internal Guid Id {get;}
    internal bool Current=>!disposed&&scope.IsCurrent;
    internal MobilePlayer(Guid id,MobileRuntime runtime,IManagedCapabilityScope scope,Action back,Action<Guid> open,Action<string,Control> dialog,Action close,bool autoplay=false,PeerPlaybackSource? remote=null){
        this.remote=remote;
        Id=id;this.runtime=runtime;this.scope=scope;this.back=back;this.open=open;this.dialog=dialog;this.close=close;bookmarks=new(runtime.Profile);stop=CancellationTokenSource.CreateLinkedTokenSource(scope.Stopping);audioFocus=new(()=>Dispatcher.UIThread.Post(()=>Run(PauseAndSave)));
        play=Ui.IconButton("Воспроизвести","player-play",()=>Run(Toggle));
        seek.Padding=new Thickness(0);seek.Resources["SliderPreContentMargin"]=new GridLength(6);seek.Resources["SliderPostContentMargin"]=new GridLength(6);
        title.VerticalAlignment=VerticalAlignment.Center;title.TextWrapping=Avalonia.Media.TextWrapping.NoWrap;title.TextTrimming=Avalonia.Media.TextTrimming.CharacterEllipsis;
        var queueButton=Ui.IconButton("Видео в текущей папке","list",()=>Run(ShowQueue));queueButton.IsVisible=remote==null;
        header.Content=new Border{Child=Ui.Grid("Auto,*,Auto,Auto",Ui.IconButton(remote==null?"В медиатеку":"К устройству","arrow-left",()=>Run(async()=>{await PauseAndSave();back();})),title,queueButton,Ui.IconButton("Настройки плеера","settings",()=>Run(ShowSettings))),Padding=new Thickness(4,0),Background=AppTheme.Brush("bg")};
        surface.SurfaceTapped=()=>{lastInteraction=DateTime.UtcNow;SetChrome(!chrome);};
        AddHandler(PointerPressedEvent,(_,_)=>lastInteraction=DateTime.UtcNow,Avalonia.Interactivity.RoutingStrategies.Tunnel,handledEventsToo:true);
        AutomationProperties.SetName(seek,"Позиция видео");seek.AddHandler(PointerPressedEvent,(_,_)=>dragging=true,Avalonia.Interactivity.RoutingStrategies.Tunnel);
        seek.AddHandler(PointerReleasedEvent,(_,_)=>{dragging=false;long target=(long)seek.Value;Run(()=>Change(p=>{p.Time=Math.Clamp(target,0,duration);completed=false;}));},Avalonia.Interactivity.RoutingStrategies.Bubble,handledEventsToo:true);
        seek.KeyUp+=(_,e)=>{if(e.Key is Key.Left or Key.Right){long target=(long)seek.Value;Run(()=>Change(p=>{p.Time=Math.Clamp(target,0,duration);completed=false;}));}};
        var buttons=Ui.Grid("*,48,48,48,48,48,48,*",new Border(),Ui.IconButton("Предыдущее видео","player-track-prev",()=>Run(()=>Adjacent(-1))),Ui.IconButton("Назад на 10 секунд","rewind-backward-10",()=>Run(()=>Change(p=>{p.Time=Math.Max(0,p.Time-10000);completed=false;}))),play,Ui.IconButton("Вперёд на 30 секунд","rewind-forward-30",()=>Run(()=>Change(p=>p.Time=Math.Min(duration,p.Time+30000)))),Ui.IconButton("Следующее видео","player-track-next",()=>Run(()=>Adjacent(1))),Ui.IconButton("Громкость","volume",ShowVolume),new Border());
        status.IsVisible=false;status.PropertyChanged+=(_,e)=>{if(e.Property==TextBlock.TextProperty)status.IsVisible=!string.IsNullOrWhiteSpace(status.Text);};
        controls.Content=new Border{Child=Ui.Column(0,Ui.Grid("Auto,*",clock,seek),buttons,status),Padding=new Thickness(8,0),Background=AppTheme.Brush("bg")};clock.VerticalAlignment=status.VerticalAlignment=VerticalAlignment.Center;clock.Margin=new Thickness(0,0,8,0);
        layout.Children.Add(header);Grid.SetRow(surface,1);layout.Children.Add(surface);Grid.SetRow(controls,2);layout.Children.Add(controls);Content=layout;
        timer=new(TimeSpan.FromMilliseconds(500),DispatcherPriority.Background,async(_,_)=>await Tick());
        bool first=true;AttachedToVisualTree+=(_,_)=>{timer.Start();if(remote==null)Run(LoadInfo);if(first&&autoplay)Run(Toggle);first=false;};DetachedFromVisualTree+=(_,_)=>timer.Stop();
    }
    void Run(Func<Task> action){if(!Current)return;_ =scope.RunAsync(async _=>{try{await Dispatcher.UIThread.InvokeAsync(action);}catch(OperationCanceledException){}catch(Exception e)when(e is not OutOfMemoryException){await runtime.Profile.RecordAsync("android.playback.failed",e);await Dispatcher.UIThread.InvokeAsync(()=>status.Text="Не удалось открыть видео. Проверьте файл и повторите воспроизведение.");}});}
    async Task LoadInfo(){var result=await runtime.Library.ReadAsync(stop.Token);if(!result.Success)return;var selected=result.Value!.Videos.FirstOrDefault(v=>v.Id==Id);if(selected!=null){queue=result.Value.Videos.Where(v=>v.Availability=="available"&&Path.GetDirectoryName(v.DisplayPath)==Path.GetDirectoryName(selected.DisplayPath)).OrderBy(v=>v.Metadata.Episode).ThenBy(v=>v.FileName,StringComparer.CurrentCultureIgnoreCase).ToArray();await Dispatcher.UIThread.InvokeAsync(()=>{title.Text=selected.Metadata.Title;if(player==null&&selected.Progress is {DurationMs:>0} p){duration=p.DurationMs;position=p.Watched?0:p.PositionMs;seek.Maximum=duration;seek.Value=position;clock.Text=Time(position)+" / "+Time(duration);}});}}
    async Task<bool> Initialize(){
        if(remote!=null){remoteStream=await remote.OpenAsync(stop.Token);remoteInput=new(remoteStream);file=remote.Metadata(Id);}
        else{var resolved=await runtime.Library.ResolvePlaybackAsync(Id,stop.Token);if(!resolved.Success){await Dispatcher.UIThread.InvokeAsync(()=>status.Text=resolved.Error!.Message);return false;}file=resolved.Value!;}
        var bookmark=await bookmarks.ReadAsync(Id,file.Hash,stop.Token);resume=bookmark is {Completed:false}?bookmark.PositionMs:0;completed=bookmark?.Completed??false;
        // Android has its own LibVLC option set; desktop CLI switches are not portable.
        // Core invokes Java System.loadLibrary, which needs the activity's
        // Java-dispatched thread/ClassLoader. Decoder work stays off the UI.
        Core.Initialize();
        await Task.Run(()=>{
            LibVLC? opened=null;MediaPlayer? decoder=null;Media? input=null;
            try{
                opened=new LibVLC();decoder=new MediaPlayer(opened){Volume=volume,EnableKeyInput=false,EnableMouseInput=false};input=remoteInput==null?new Media(opened,file.Path,FromType.FromPath):new Media(opened,remoteInput);
                vlc=opened;player=decoder;media=input;
            }
            catch{input?.Dispose();decoder?.Dispose();opened?.Dispose();throw;}
        },stop.Token);
        await Dispatcher.UIThread.InvokeAsync(()=>{surface.Player=player;title.Text=file.Title;status.Text="";});return true;
    }
    async Task Toggle(){await gate.WaitAsync(stop.Token);try{
        if(remote!=null&&remoteInput?.Failed==true){await Save();if(remoteStream!=null)await remoteStream.DisposeAsync();await Task.Run(()=>{player?.Stop();media?.Dispose();player?.Dispose();remoteInput?.Dispose();vlc?.Dispose();});player=null;media=null;vlc=null;remoteStream=null;remoteInput=null;}
        if(player==null&&!await Initialize())return;
        bool wasPlaying=await Task.Run(()=>player!.IsPlaying,stop.Token);
        if(!wasPlaying&&(!MainActivity.Foreground||!audioFocus.Acquire())){status.Text="Звук сейчас занят другим приложением. Повторите воспроизведение.";return;}
        await Task.Run(()=>{if(wasPlaying)player!.SetPause(true);else if(player!.State==VLCState.Paused)player.SetPause(false);else{completed=false;if(!player.Play(media!))throw new IOException("Native playback rejected");}},stop.Token);if(wasPlaying)audioFocus.Release();
    }finally{gate.Release();}}
    async Task Change(Action<MediaPlayer> change){await gate.WaitAsync(stop.Token);try{if(player!=null)await Task.Run(()=>change(player),stop.Token);}finally{gate.Release();}}
    async Task Save(){if(file==null||duration<=0)return;await bookmarks.SaveAsync(Id,new(file.Hash,Math.Clamp(position,0,duration),duration,completed));saved=DateTime.UtcNow;}
    async Task PauseAndSave(){await gate.WaitAsync();try{if(player!=null)await Task.Run(()=>{player.SetPause(true);position=Math.Max(0,player.Time);duration=Math.Max(duration,player.Length);});await Save();}finally{gate.Release();}await Dispatcher.UIThread.InvokeAsync(()=>{audioFocus.Release();surface.KeepAwake(false);});}
    internal Task SuspendAsync()=>PauseAndSave();
    void SetChrome(bool visible){chrome=visible;header.IsVisible=controls.IsVisible=visible;}
    internal bool Back(){if(chrome)return false;lastInteraction=DateTime.UtcNow;SetChrome(true);return true;}
    internal void Obscure(bool value){obscured=value;surface.IsVisible=!value;if(value)Run(PauseAndSave);}
    async Task Tick(){
        if(!Current||ticking||!await gate.WaitAsync(0))return;ticking=true;
        try{if(player==null)return;var sample=await Task.Run(()=>{player.Volume=volume;return (Time:player.Time,Length:player.Length,State:player.State,Playing:player.IsPlaying);});if(!Current)return;
            duration=Math.Max(duration,sample.Length);if(resume>0&&duration>0){long target=Math.Min(resume,duration);resume=0;await Task.Run(()=>player.Time=target);}else if(remoteInput?.Failed!=true)position=Math.Max(0,sample.Time);
            if(remoteInput?.Failed!=true&&sample.State==VLCState.Ended&&duration>0){completed=true;position=duration;}
            if(DateTime.UtcNow-saved>TimeSpan.FromSeconds(3))await Save();
            if(!dragging){seek.Maximum=Math.Max(1,duration);seek.Value=position;}
            clock.Text=Time(position)+" / "+Time(duration);
            if(shownPlaying!=sample.Playing){shownPlaying=sample.Playing;play.Content=Ui.Icon(sample.Playing?"player-pause":"player-play");AutomationProperties.SetName(play,sample.Playing?"Пауза":"Воспроизвести");}
            surface.KeepAwake(sample.Playing&&!obscured);
            if(sample.Playing&&!obscured&&!dragging&&chrome&&DateTime.UtcNow-lastInteraction>TimeSpan.FromSeconds(4))SetChrome(false);
            if(sample.State==VLCState.Error)status.Text="Формат не удалось воспроизвести. Проверьте файл или выберите другое видео.";
            if(remoteInput?.Failed==true){status.Text="Связь с устройством потеряна. Повторите воспроизведение или получите локальную копию в разделе «Устройства».";SetChrome(true);AutomationProperties.SetName(play,"Повторить воспроизведение");}
        }catch(OperationCanceledException){}catch(Exception e)when(e is not OutOfMemoryException){await runtime.Profile.RecordAsync("android.playback.tick-failed",e);}finally{ticking=false;gate.Release();}
    }
    static string Time(long ms)=>TimeSpan.FromMilliseconds(Math.Max(0,ms)).ToString(ms>=3600000?@"h\:mm\:ss":@"m\:ss");
    async Task Adjacent(int direction){int index=Array.FindIndex(queue,v=>v.Id==Id)+direction;if(index<0||index>=queue.Length){await Dispatcher.UIThread.InvokeAsync(()=>status.Text="В этой стороне больше нет видео.");return;}await PauseAndSave();await Dispatcher.UIThread.InvokeAsync(()=>open(queue[index].Id));}
    Task ShowQueue(){var rows=Ui.Column(4);foreach(var video in queue){var captured=video.Id;var button=Ui.Button(video.Metadata.Title,()=>{close();if(captured!=Id)open(captured);},video.Id==Id?"active":"flat");button.HorizontalAlignment=HorizontalAlignment.Stretch;if(button.Content is TextBlock label)label.TextAlignment=Avalonia.Media.TextAlignment.Left;rows.Children.Add(button);}dialog("Видео в папке",rows.Children.Count==0?Ui.Text("В папке нет доступных видео."):rows);return Task.CompletedTask;}
    void ShowVolume(){var slider=new Slider{Minimum=0,Maximum=100,Value=volume,MinHeight=48};AutomationProperties.SetName(slider,"Громкость видео");slider.ValueChanged+=(_,_)=>volume=(int)slider.Value;dialog("Громкость",slider);}
    sealed record Track(int Id,string Name){public override string ToString()=>Id==-1?"Выключено":Name;}
    async Task ShowSettings(){
        if(player==null){dialog("Плеер",Ui.Text("Начните воспроизведение, чтобы выбрать дорожки и скорость.","supporting"));return;}
        await gate.WaitAsync(stop.Token);(TrackDescription[] Audio,TrackDescription[] Sub,int AudioId,int SubId,float Rate) tracks;
        try{tracks=await Task.Run(()=>(player.AudioTrackDescription,player.SpuDescription,player.AudioTrack,player.Spu,player.Rate),stop.Token);}finally{gate.Release();}
        var rows=Ui.Column(12);
        void SelectTrack(string label,TrackDescription[] choices,int selected,bool sub){rows.Children.Add(Ui.Text(label,"label"));var options=choices.Select(t=>new Track(t.Id,t.Name)).ToArray();if(options.Length==0){rows.Children.Add(Ui.Text(sub?"В файле нет встроенных субтитров.":"В файле нет звуковых дорожек.","supporting"));return;}var choice=new ComboBox{ItemsSource=options,SelectedIndex=Array.FindIndex(options,t=>t.Id==selected),MinHeight=48,HorizontalAlignment=HorizontalAlignment.Stretch};AutomationProperties.SetName(choice,label);choice.SelectionChanged+=(_,_)=>{if(choice.SelectedItem is Track t)Run(()=>Change(p=>{if(sub)p.SetSpu(t.Id);else p.SetAudioTrack(t.Id);}));};rows.Children.Add(choice);}
        SelectTrack("Звуковая дорожка",tracks.Audio,tracks.AudioId,false);SelectTrack("Субтитры",tracks.Sub,tracks.SubId,true);
        float[] speeds=[.5f,.75f,1,1.25f,1.5f,2];var rate=new ComboBox{ItemsSource=speeds.Select(v=>v.ToString("0.##")+"×").ToArray(),SelectedIndex=Array.FindIndex(speeds,v=>Math.Abs(v-tracks.Rate)<.01),MinHeight=48,HorizontalAlignment=HorizontalAlignment.Stretch};AutomationProperties.SetName(rate,"Скорость видео");rate.SelectionChanged+=(_,_)=>{if(rate.SelectedIndex>=0)Run(()=>Change(p=>p.SetRate(speeds[rate.SelectedIndex])));};rows.Children.Add(Ui.Text("Скорость","label"));rows.Children.Add(rate);dialog("Настройки плеера",rows);
    }
    public ValueTask DisposeAsync()=>new(disposal??=DisposeCore());
    async Task DisposeCore(){
        disposed=true;timer.Stop();stop.Cancel();await gate.WaitAsync();
        try{if(remoteStream!=null){await remoteStream.DisposeAsync();remoteStream=null;}if(player!=null)await Task.Run(()=>{player.SetPause(true);position=Math.Max(0,player.Time);duration=Math.Max(duration,player.Length);});await Save();await Dispatcher.UIThread.InvokeAsync(()=>{audioFocus.Dispose();surface.Player=null;surface.KeepAwake(false);});await Task.Run(()=>{player?.Stop();media?.Dispose();player?.Dispose();remoteInput?.Dispose();vlc?.Dispose();});player=null;media=null;vlc=null;remoteInput=null;}finally{gate.Release();stop.Dispose();}
    }
}
