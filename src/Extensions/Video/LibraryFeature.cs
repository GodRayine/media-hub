using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Video;
internal sealed class LibraryFeature {
    string category="Все видео";
    const string Home="media.video:library.home";
    public void Register(IExtensionRegistrar r){
        r.AddNavigation(new("media.video:library.nav","media.video:section",Home,"Медиатека",10));
        r.AddPage(new(Home,"media.video:section","Медиатека",c=>Column(Text("Медиатека","h1"),
            Text("Ваши видео и сохранённые позиции просмотра.","muted"),
            Row(new[]{"Все видео","Фильмы","Сериалы"}.Select(name=>Button(name,()=>{category=name;c.Refresh();},category==name?"active":"flat")).ToArray()),
            Frame(Text("В медиатеке пока нет видео","h2"),Text("Локальные файлы ещё не добавлены. Импорт и сохранение медиатеки пока недоступны.","muted"),Button("Открыть загрузки",()=>c.Navigate("media.video:downloads.home"),"primary")))));
        r.AddPage(new("media.video:library.detail","media.video:section","Сведения о видео",c=>Column(Text("Сведения о видео","h1"),Text("Локальное видео не выбрано."),Button("В медиатеку",()=>c.Navigate(Home)))));
    }
}
