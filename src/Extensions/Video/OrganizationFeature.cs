using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Video;

internal sealed class OrganizationFeature {
    const string Home="media.video:organization.home",ImportPage="media.video:organization.import",PlanPage="media.video:organization.plan",Section="media.video:section";
    string title="Spring",kind="Фильм",season="1",episode="1",target="Spring (2019)",result="";
    public void Register(IExtensionRegistrar r) {
        r.AddNavigation(new("media.video:organization.nav",Section,Home,"Организация",30));
        r.AddPage(new(Home,Section,"Организация файлов",BuildPage));
        r.AddPage(new(ImportPage,Section,"Распознавание",Import));
        r.AddPage(new(PlanPage,Section,"План размещения",Plan));
        r.AddAction(new("media.video:organization.add","media.video:section:add","Добавить",(c,a)=>c.Navigate(ImportPage)));
        r.AddAction(new("media.video:organization.plan-action","video.organization","Организовать файлы",(c,a)=>{title=a.GetValueOrDefault("title","Видео");c.Navigate(PlanPage);}));
    }
    ViewNode BuildPage(IExtensionContext c)=>Column(Text("Организация видеофайлов","h1"),
        Text("Добавляйте материалы в библиотеку. Изменения файлов всегда начинаются с предварительного просмотра.","muted"),
        Grid(2,Frame(Text("Существующие файлы","h2"),Text("Импорт не перемещает и не переименовывает оригиналы.","muted"),Button("Добавить файлы",()=>c.Navigate(ImportPage),"primary")),
        Frame(Text("Размещение","h2"),Text("Проверьте новые имена и совпадения перед применением.","muted"),Button("Создать план",()=>c.Navigate(PlanPage)))),
        Text(result,"status"));
    ViewNode Import(IExtensionContext c)=>Column(Text("Распознавание файлов","h1"),
        Frame(Text("Spring.2019.1080p.mkv","h2"),Text("Найден один файл / 4,2 ГБ / исходник останется на месте","muted")),
        Grid(2,Column(Input("Название",title,s=>title=s),Select("Тип материала",["Фильм","Сериал"],kind,s=>{kind=s;c.Refresh();})),
            kind=="Сериал"?Column(Input("Сезон",season,s=>season=s),Input("Серия",episode,s=>episode=s)):Column(Text("Фильм / 2019","h2"),Text("Название можно исправить вручную.","muted"))),
        Text("Если файл уже добавлен, будет использована существующая запись. Одинаковые имена не означают одинаковое содержимое.","small"),
        Button("Добавить без перемещения",()=>{result="Spring добавлен в демонстрационную медиатеку. Исходный файл не перемещён.";c.Navigate(Home);},"primary"),
        Button("Показать пропавший файл",()=>c.ShowDialog("Файл недоступен",Column(Text("Запись сохранена. Подключите накопитель или выберите новое расположение.","error"),Button("Найти расположение",()=>{c.CloseDialog();c.Notify("Выбор папки предусмотрен платформенным адаптером");},"primary")))));
    ViewNode Plan(IExtensionContext c) {
        var collision=target=="Spring (2019)";
        return Column(Text("План размещения","h1"),Text(title,"h2"),
            Input("Новая папка фильма",target,s=>target=s),Button("Проверить план",c.Refresh),
            Grid(2,Frame(Text("Сейчас","h2"),Text("Видео / Spring.mkv")),Frame(Text("После","h2"),Text("Видео / "+target+" / Spring.mkv"))),
            Frame(Text(collision?"Найдено совпадение имени":"План готов","h2"),Text(collision?"В целевой папке уже есть Spring.mkv. Перезапись запрещена. Измените имя папки и проверьте снова.":"Будет перенесён 1 файл. Проверка содержимого и источника повторится перед применением.",collision?"error":"status"),
            Button("Применить план",()=>c.ShowDialog("Применить план размещения?",Column(Text("Перенести Spring.mkv в "+target+"? Оригинал удаляется только после проверки новой копии."),Button("Подтвердить перенос",()=>{result="План подтверждён в макете. Реальные файлы не изменялись.";c.CloseDialog();c.Navigate(Home);},"primary"))),"primary",!collision)),
            Text("Изменившийся исходник, потерянный доступ и нехватка места остановят план. Частично выполненные шаги будут показаны отдельно.","small"));
    }
}
