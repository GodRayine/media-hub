using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Video;
internal sealed class PlaybackFeature {
    public void Register(IExtensionRegistrar r){
        r.AddAction(new("media.video:playback.open","video.playback","Открыть просмотр",(c,a)=>c.Navigate("media.video:playback.player",a),a=>a.GetValueOrDefault("local")=="true","primary",10));
        r.AddPage(new("media.video:playback.player","media.video:section","Просмотр",c=>Column(Text("Просмотр видео","h1"),
            Frame(Text("Проигрыватель ещё не подключён","h2"),Text("Воспроизведение, дорожки и сохранение позиции станут доступны после подключения плеера.","muted")),
            Button("В медиатеку",()=>c.Navigate("media.video:library.home")))));
    }
}
