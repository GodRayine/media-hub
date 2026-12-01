using Avalonia.Controls;
using Avalonia;
using Avalonia.Threading;
using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
namespace MediaHub.Desktop;
public sealed partial class ShellWindow {
    LocalPlayer? localPlayer;Task playerRelease=Task.CompletedTask;
    Border? fullscreenPlayer;WindowState beforeFullscreen;Guid? explicitNext;bool autoAdvance;
    void OpenNext(Guid id){explicitNext=id;Navigate("media.video:playback.player",new Dictionary<string,string>{{"id",id.ToString()},{"local","true"}});}
    void TogglePlayerFullscreen(){
        if(fullscreenPlayer!=null){ExitPlayerFullscreen();BuildShell();return;}
        if(localPlayer==null||layers==null||overlay!=null)return;
        DetachPlayerForRender();beforeFullscreen=WindowState;localPlayer.FullscreenChanged(true);
        foreach(var child in layers.Children)child.IsVisible=false;
        fullscreenPlayer=new Border{Background=AppTheme.Brush("bg"),Padding=new Thickness(16),Child=localPlayer};
        layers.Children.Add(fullscreenPlayer);WindowState=WindowState.FullScreen;localPlayer.Fit(ClientSize.Width-32,ClientSize.Height);localPlayer.Focusable=true;localPlayer.Focus();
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
    void DetachPlayerForRender(){if(localPlayer?.Parent is Border parent&&ReferenceEquals(parent.Child,localPlayer))parent.Child=null;}
    internal Control Player(ViewNode node,IExtensionContext context){
        if(context is not IScopedExtensionContext bridge||!bridge.Scope.Allows(new(Right.Playback,"media"))||!bridge.Scope.Allows(new(Right.LibraryRead,"media")))return Ui.Text("Нет разрешения на воспроизведение видео.","error");
        if(videoLibrary==null||profileStore==null)return Ui.Text("Видеотека ещё не открыта.","status");
        if(!Guid.TryParse(node.Value,out var id))return Ui.Column(16,Ui.Text("Выберите локальное видео в медиатеке.","muted"),Ui.Button("В медиатеку",()=>Navigate("media.video:library.home")));
        if(localPlayer==null||!localPlayer.Current||!localPlayer.MatchesStyle||localPlayer.Video!=id){
            if(localPlayer!=null)playerRelease=localPlayer.DisposeAsync().AsTask();
            localPlayer=new(id,videoLibrary,profileStore,bridge.Scope,()=>Navigate("media.video:library.home"),options.NativePlayback,playerRelease,OpenNext,TogglePlayerFullscreen,PickPlaybackSubtitleAsync,autoAdvance,value=>autoAdvance=value);
            localPlayer.Diagnostics(e=>profileStore.RecordAsync("playback.failed",e));
            if(explicitNext==id){explicitNext=null;var active=localPlayer;Dispatcher.UIThread.Post(()=>{if(ReferenceEquals(active,localPlayer)&&active.Current)active.StartExplicit();});}
        }
        localPlayer.Fit(BodyWidth,ClientSize.Height>0?ClientSize.Height:Height);return localPlayer;
    }
}
