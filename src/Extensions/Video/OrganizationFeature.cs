using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Video;
internal sealed class OrganizationFeature {
    const string Home="media.video:organization.home",Import="media.video:organization.import",Plan="media.video:organization.plan",Section="media.video:section";
    public void Register(IExtensionRegistrar r){
        r.AddNavigation(new("media.video:organization.nav",Section,Home,"Организация",30));
        r.AddPage(new(Home,Section,"Организация файлов",c=>Column(Text("Организация видеофайлов","h1"),
            Frame(Text("Файлы ещё не добавлены","h2"),Text("Импорт, распознавание и безопасное размещение пока не подключены. Файлы на диске не изменяются.","muted")),Button("В медиатеку",()=>c.Navigate("media.video:library.home")))));
        r.AddPage(new(Import,Section,"Добавление файлов",c=>Column(Text("Добавление файлов","h1"),Text("Импорт файлов пока недоступен."),Button("Назад",()=>c.Navigate(Home)))));
        r.AddPage(new(Plan,Section,"План размещения",c=>Column(Text("План размещения","h1"),Text("Нет выбранных файлов. Служба размещения ещё не подключена."),Button("Назад",()=>c.Navigate(Home)))));
        r.AddAction(new("media.video:organization.add","media.video:section:add","Добавить",(c,a)=>c.Navigate(Import)));
        r.AddAction(new("media.video:organization.plan-action","video.organization","Организовать файлы",(c,a)=>c.Navigate(Plan,a)));
    }
}
