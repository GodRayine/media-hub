using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace GeneratedExtension;

public sealed class Extension : IExtension {
    bool paired,online=true,copy=true,progress=true,control;
    string invitation="";
    const string Home="media.devices:home",Pair="media.devices:pair",Permissions="media.devices:permissions",Section="media.devices:section";
    public void Register(IExtensionRegistrar r) {
        r.AddSection(new(Section,"Устройства","devices",30));r.AddNavigation(new("media.devices:nav",Section,Home,"Домашняя сеть",10));
        r.AddPage(new(Home,Section,"Устройства",Devices));r.AddPage(new(Pair,Section,"Привязка",Pairing));r.AddPage(new(Permissions,Section,"Права устройства",Grants));
    }
    ViewNode Devices(IExtensionContext c)=>Column(Text("Устройства","h1"),Text("Связь доступна в домашней сети. На телефоне остаются выбранные локальные копии.","muted"),
        Button("Привязать устройство",()=>c.Navigate(Pair),"primary"),
        Frame(Text("Домашний ПК","h2"),Text(online?"В сети / последнее изменение только что":"Не в сети / изменения ожидают подключения","status"),
        Text(paired?"Привязано. Разрешены только выбранные действия.":"Найдено в сети. Доступ к файлам ещё не разрешён.","muted"),
        Row(Button("Права доступа",()=>c.Navigate(Permissions)),Button(online?"Показать офлайн":"Повторить подключение",()=>{online=!online;c.Refresh();},"flat")),
        Button("Копировать выбранное видео",()=>c.ShowDialog("Копирование на это устройство",Column(Text(online&&copy&&paired?"Spring / 4,2 ГБ / доступно 7 ГБ":"Копирование недоступно. Проверьте связь, привязку и право на чтение выбранной папки.","status"),Button("Копировать",()=>{c.CloseDialog();c.Notify("Копирование добавлено в демонстрационную очередь");},"primary",online&&copy&&paired))))),
        Frame(Text("Синхронизация","h2"),Text(online?"Позиции просмотра и документы сверены":"Локальные изменения сохранены. Сверка продолжится при подключении.","muted")));
    ViewNode Pairing(IExtensionContext c)=>Column(Text("Привязка устройства","h1"),Text("1. На втором устройстве откройте «Привязать устройство».","h2"),
        Text("2. Сканируйте его QR-приглашение или вставьте полное приглашение ниже. Не передавайте приглашение посторонним.","muted"),
        Input("Приглашение mhpair1",invitation,s=>invitation=s),
        Button("Проверить приглашение",()=>{if(!invitation.StartsWith("mhpair1:"))c.ShowDialog("Неверное приглашение",Column(Text("Нужно полное приглашение с другого устройства. Шестизначного кода недостаточно.","error"),Button("Вернуться",c.CloseDialog,"primary")));else c.Navigate(Permissions);},"primary"),
        Button("Показать шаг подтверждения",()=>c.Navigate(Permissions),"flat"),
        Text("Приглашение действует 2 минуты и используется один раз. Подтвердите имя и права на обоих устройствах.","small"));
    ViewNode Grants(IExtensionContext c)=>Column(Text("Права: Домашний ПК","h1"),Text("Проверьте, что запрос появился и на вашем втором устройстве.","muted"),
        Check("Читать выбранную папку «Видео»",copy,b=>copy=b),Check("Синхронизировать позиции просмотра",progress,b=>progress=b),Check("Управлять удалёнными загрузками",control,b=>control=b),
        Text("Документы, настройки и другие папки требуют отдельного разрешения. Полный доступ к диску не выдаётся.","small"),
        Row(Button("Подтвердить выбранные права",()=>{paired=true;c.Navigate(Home);},"primary"),Button("Отозвать доверие",()=>c.ShowDialog("Отозвать доверие?",Column(Text("Соединения закроются. Локальные файлы сохранятся. Повторное подключение потребует новой привязки."),Button("Отозвать",()=>{paired=false;c.CloseDialog();c.Navigate(Home);},"primary"))))));
}
