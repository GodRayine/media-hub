using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace GeneratedExtension;
public sealed class Extension : IExtension {
    const string Section="media.devices:section",Home="media.devices:home";
    public void Register(IExtensionRegistrar r){
        r.AddSection(new(Section,"Устройства","devices",30));r.AddNavigation(new("media.devices:nav",Section,Home,"Домашняя сеть",10));
        r.AddPage(new(Home,Section,"Устройства",c=>Column(Text("Устройства","h1"),Frame(Text("Подключённых устройств нет","h2"),Text("Обнаружение, привязка и обмен файлами ещё не подключены.","muted")))));
        r.AddPage(new("media.devices:pair",Section,"Привязка",c=>Column(Text("Привязка устройства","h1"),Text("Служба привязки ещё не подключена. Приглашения не создаются и не принимаются."),Button("К устройствам",()=>c.Navigate(Home)))));
        r.AddPage(new("media.devices:permissions",Section,"Права устройства",c=>Column(Text("Права устройства","h1"),Text("Нет привязанных устройств и выданных разрешений."),Button("К устройствам",()=>c.Navigate(Home)))));
    }
}
