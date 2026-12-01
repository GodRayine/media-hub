using Avalonia.Controls;
using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
namespace MediaHub.Desktop;
public sealed partial class ShellWindow {
    LocalPlayer? localPlayer;Task playerRelease=Task.CompletedTask;
    void DetachPlayerForRender(){if(localPlayer?.Parent is Border parent&&ReferenceEquals(parent.Child,localPlayer))parent.Child=null;}
    internal Control Player(ViewNode node,IExtensionContext context){
        if(context is not IScopedExtensionContext bridge||!bridge.Scope.Allows(new(Right.Playback,"media"))||!bridge.Scope.Allows(new(Right.LibraryRead,"media")))return Ui.Text("Нет разрешения на воспроизведение видео.","error");
        if(videoLibrary==null||profileStore==null)return Ui.Text("Видеотека ещё не открыта.","status");
        if(!Guid.TryParse(node.Value,out var id))return Ui.Column(16,Ui.Text("Выберите локальное видео в медиатеке.","muted"),Ui.Button("В медиатеку",()=>Navigate("media.video:library.home")));
        if(localPlayer==null||!localPlayer.Current||!localPlayer.MatchesStyle||localPlayer.Video!=id){
            if(localPlayer!=null)playerRelease=localPlayer.DisposeAsync().AsTask();
            localPlayer=new(id,videoLibrary,profileStore,bridge.Scope,()=>Navigate("media.video:library.home"),options.NativePlayback,playerRelease);
            localPlayer.Diagnostics(e=>profileStore.RecordAsync("playback.failed",e));
        }
        localPlayer.Fit(BodyWidth,ClientSize.Height>0?ClientSize.Height:Height);return localPlayer;
    }
}
