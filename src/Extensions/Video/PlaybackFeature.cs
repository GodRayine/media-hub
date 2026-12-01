using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Video;
internal sealed class PlaybackFeature {
    public void Register(IExtensionRegistrar r){
        r.AddAction(new("media.video:playback.open","video.playback","Открыть просмотр",(c,a)=>c.Navigate("media.video:playback.player",a),a=>a.GetValueOrDefault("local")=="true"&&Guid.TryParse(a.GetValueOrDefault("id"),out _),"primary",10));
        r.AddPage(new("media.video:playback.player","media.video:section","Просмотр",c=>Guid.TryParse(c.Arguments.GetValueOrDefault("id"),out var id)?LocalPlayer(id):Column(Text("Просмотр видео","h1"),Text("Выберите локальное видео в медиатеке.","muted"),Button("В медиатеку",()=>c.Navigate("media.video:library.home")))));
    }
}
