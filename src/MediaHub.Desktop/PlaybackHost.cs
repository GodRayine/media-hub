using Avalonia.Controls;
using Avalonia;
using Avalonia.Threading;
using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
namespace MediaHub.Desktop;
public sealed partial class ShellWindow {
    LocalPlayer? localPlayer;Task playerRelease=Task.CompletedTask;
    Border? fullscreenPlayer;WindowState beforeFullscreen;Guid? explicitNext;bool autoAdvance;
    void OpenNext(Guid id){
        explicitNext=id;var nextArguments=new Dictionary<string,string>{{"id",id.ToString()},{"local","true"}};
        if(fullscreenPlayer==null){Navigate("media.video:playback.player",nextArguments);return;}
        // X11 window-state messages are asynchronous. Replacing the content must
        // not leave/re-enter OS fullscreen while the previous decoder is released.
        arguments=nextArguments;fullscreenPlayer.Child=null;
        var replacement=Player(V.LocalPlayer(id),Context("media.video"));
        localPlayer?.FullscreenChanged(true);fullscreenPlayer.Child=replacement;ScheduleSave();
    }
    void TogglePlayerFullscreen(){
        if(fullscreenPlayer!=null){ExitPlayerFullscreen();BuildShell();return;}
        if(localPlayer==null||layers==null||overlay!=null)return;
        DetachPlayerForRender();beforeFullscreen=WindowState;localPlayer.FullscreenChanged(true);
        foreach(var child in layers.Children)child.IsVisible=false;
        fullscreenPlayer=new Border{Background=AppTheme.Brush("bg"),Padding=new Thickness(0),Child=localPlayer};
        layers.Children.Add(fullscreenPlayer);WindowState=WindowState.FullScreen;localPlayer.Focusable=true;localPlayer.Focus();
    }
    void ExitPlayerFullscreen(){
        if(fullscreenPlayer==null)return;fullscreenPlayer.Child=null;
        layers?.Children.Remove(fullscreenPlayer);fullscreenPlayer=null;localPlayer?.FullscreenChanged(false);
        WindowState=beforeFullscreen;if(layers!=null)foreach(var child in layers.Children)child.IsVisible=true;
    }
    Task<string?> PickPlaybackSubtitleAsync(){
        if(videoLibrary==null||localPlayer==null)return Task.FromResult<string?>(null);
        var completion=new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var input=new TextBox{PlaceholderText="Полный путь к SRT, ASS, SSA, VTT или SUB"};Avalonia.Automation.AutomationProperties.SetName(input,"Путь к субтитрам");
        var error=Ui.Text("","error");Button? choose=null;
        choose=Ui.Button("Подключить субтитры",()=>_ =GuardAsync(async()=>{
            choose!.IsEnabled=false;var path=input.Text??"";var result=await Task.Run(()=>videoLibrary.PrepareSubtitleAsync(path,default));
            if(completion.Task.IsCompleted)return;
            if(result.Success){completion.TrySetResult(result.Value);CloseOverlay();}else{error.Text="Выберите доступный файл субтитров до 10 МБ: SRT, ASS, SSA, VTT или SUB.";choose.IsEnabled=true;}
        }),"primary");
        ShowOverlay("Внешние субтитры",Ui.Column(16,Ui.Text("Укажите локальный файл. Копия сохранится в профиле; исходник останется на месте.","muted"),Ui.Text("Файл субтитров","label"),input,error,choose),"Отмена","primary");
        overlayClosed=()=>completion.TrySetResult(null);return completion.Task;
    }
    void DetachPlayerForRender(){if(localPlayer?.Parent is Border parent&&ReferenceEquals(parent.Child,localPlayer))parent.Child=null;else if(localPlayer?.Parent is ContentControl host&&ReferenceEquals(host.Content,localPlayer))host.Content=null;}
    internal Control Player(ViewNode node,IExtensionContext context){
        if(context is not IScopedExtensionContext bridge)return Ui.Text("Нет разрешения на воспроизведение видео.","error");
        MediaHub.Infrastructure.PeerPlaybackSource? remote=null;
        if(context.Arguments.TryGetValue("peer",out var peerRaw)){
            if(!bridge.Scope.Allows(new(Right.Playback,"peer"))||!bridge.Scope.Allows(new(Right.PeerControl,"lan"))||peers?.Node==null||!Guid.TryParse(peerRaw,out var peer)||!context.Arguments.TryGetValue("asset",out var assetRaw)||assetRaw.Length>8192)return Ui.Text("Нет разрешения на просмотр с устройства.","error");
            var asset=System.Text.Json.JsonSerializer.Deserialize<DeviceFile>(assetRaw);if(asset==null||asset.Document!=Guid.Empty)return Ui.Text("Выберите доступное видео.","error");
            remote=new(peers.Node,peer,new(asset.Root,asset.Sha256,asset.Bytes,asset.Name,asset.Format));
        }else if(!bridge.Scope.Allows(new(Right.Playback,"media"))||!bridge.Scope.Allows(new(Right.LibraryRead,"media")))return Ui.Text("Нет разрешения на воспроизведение видео.","error");
        if(videoLibrary==null||profileStore==null)return Ui.Text("Видеотека ещё не открыта.","status");
        if(!Guid.TryParse(node.Value,out var id))return Ui.Column(16,Ui.Text("Выберите локальное видео в медиатеке.","muted"),Ui.Button("В медиатеку",()=>Navigate("media.video:library.home")));
        bool keepFiles=localPlayer?.FilesOpen==true;
        if(localPlayer==null||!localPlayer.Current||!localPlayer.MatchesStyle||localPlayer.Video!=id||localPlayer.RemotePeer!=remote?.Peer){
            if(localPlayer!=null)playerRelease=localPlayer.DisposeAsync().AsTask();
            var source=remote;
            localPlayer=new(id,videoLibrary,profileStore,bridge.Scope,()=>Navigate(source==null?"media.video:library.home":"media.devices:device",source==null?null:new Dictionary<string,string>{{"peer",source.Peer.ToString()}}),options.NativePlayback,playerRelease,OpenNext,TogglePlayerFullscreen,PickPlaybackSubtitleAsync,source==null&&autoAdvance,value=>autoAdvance=value,source);
            MediaHub.Hosting.ScopedPlaybackOwner.Register(bridge.Scope,localPlayer);localPlayer.FilesOpen=remote==null&&keepFiles;
            localPlayer.Diagnostics(e=>profileStore.RecordAsync("playback.failed",e));
            if(explicitNext==id||node.Arguments.GetValueOrDefault("autoplay")=="true"||arguments.GetValueOrDefault("autoplay")=="true"){explicitNext=null;var cleaned=new Dictionary<string,string>(arguments);cleaned.Remove("autoplay");arguments=cleaned;var active=localPlayer;Dispatcher.UIThread.Post(()=>{if(ReferenceEquals(active,localPlayer)&&active.Current)active.StartExplicit();});}
        }
        return localPlayer;
    }
}
