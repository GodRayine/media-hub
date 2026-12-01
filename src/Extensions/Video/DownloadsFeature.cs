using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Video;
internal sealed class DownloadsFeature {
    const string Home="media.video:downloads.home",Plan="media.video:downloads.plan",Section="media.video:section";
    public void Register(IExtensionRegistrar r){
        r.AddNavigation(new("media.video:downloads.nav",Section,Home,"Загрузки",25));
        r.AddPage(new(Home,Section,"Загрузки",c=>Column(Text("Загрузки","h1"),Frame(Text("Заданий пока нет","h2"),Text("Служба загрузок ещё не подключена. Торренты и прямые ссылки пока не скачиваются.","muted"),Button("К источникам",()=>c.Navigate("media.video:sites.home"))))));
        r.AddPage(new(Plan,Section,"Выбор загрузки",c=>Column(Text("Выбор загрузки","h1"),
            Text("Для создания задания нужна подключённая служба загрузок.","muted"),
            Frame(Text("Загрузка пока недоступна","h2"),Text("Для выбора настоящих файлов и папки нужен подключённый движок загрузки. Задание не создано.","muted"),Button("Добавить в очередь",()=>{},"primary",false)),
            Button("К источникам",()=>c.Navigate("media.video:sites.home")))));
        r.AddAction(new("media.video:downloads.plan-action","video.download.plan","Выбрать загрузку",(c,a)=>c.Navigate(Plan,a),Style:"primary"));
    }
}
