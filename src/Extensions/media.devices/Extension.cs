using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace GeneratedExtension;
public sealed partial class Extension : IExtension {
    const string Section="media.devices:section",Home="media.devices:home",Detail="media.devices:device",Files="media.devices:files",Jobs="media.devices:jobs",Conflicts="media.devices:conflicts";
    public void Register(IExtensionRegistrar r){
        r.AddSection(new(Section,"Устройства","devices",30));r.AddNavigation(new("media.devices:nav",Section,Home,"Домашняя сеть",10));
        r.AddPage(new(Home,Section,"Устройства",Page));r.AddPage(new(Detail,Section,"Устройство",DevicePage));
        r.AddPage(new(Files,Section,"Файлы устройства",FilesPage));r.AddPage(new(Jobs,Section,"Загрузки устройства",JobsPage));
        r.AddPage(new(Conflicts,Section,"Изменения устройств",ConflictsPage));
        r.AddPage(new("media.devices:player",Section,"Просмотр",c=>Guid.TryParse(c.Arguments.GetValueOrDefault("id"),out var id)?LocalPlayer(id):Text("Выберите видео на устройстве.","status")){Layout=PageLayout.Workspace});
    }
}
