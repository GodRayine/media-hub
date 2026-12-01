using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Video;

internal sealed class DownloadsFeature {
    const string Home="media.video:downloads.home",Plan="media.video:downloads.plan",Section="media.video:section";
    string quality="1080p · 8,2 ГБ",root="Видео · свободно 7 ГБ",job="Загружается",title="Spring";
    bool first=true,second,added;
    public void Register(IExtensionRegistrar r) {
        r.AddNavigation(new("media.video:downloads.nav",Section,Home,"Загрузки",25));
        r.AddPage(new(Home,Section,"Загрузки",Queue));r.AddPage(new(Plan,Section,"Выбор загрузки",DownloadPlan));
        r.AddAction(new("media.video:downloads.plan-action","video.download.plan","Выбрать загрузку",(c,a)=>{title=a.GetValueOrDefault("title","Spring");c.Navigate(Plan);},Style:"primary"));
    }
    ViewNode DownloadPlan(IExtensionContext c) {
        var error=!first&&!second?"Выберите хотя бы один файл.":root.StartsWith("Недоступна")?"Доступ к папке потерян. Выберите папку заново.":quality.StartsWith("1080")?"Нужно 8,2 ГБ, доступно 7 ГБ. Выберите 720p или другую папку.":"";
        return Column(Text("Выбор загрузки","h1"),Text(title,"title"),
            Grid(2,Column(Select("Качество",["1080p · 8,2 ГБ","720p · 4,2 ГБ"],quality,s=>{quality=s;c.Refresh();}),
            Check("Основной фильм",first,b=>{first=b;c.Refresh();}),Check("Дополнительные материалы",second,b=>{second=b;c.Refresh();})),
            Column(Select("Папка",["Видео · свободно 7 ГБ","Недоступна · требуется доступ"],root,s=>{root=s;c.Refresh();}),Text("Имена: Spring / Spring.mkv. Совпадения проверяются повторно перед началом.","muted"))),
            Frame(Text("Проверка плана","h2"),Text(error.Length>0?error:"4,2 ГБ / выбранные файлы / конфликтов имён нет",error.Length>0?"error":"status"),
            Button("Добавить в очередь",()=>{added=true;job="В очереди";c.Navigate(Home);},"primary",error.Length==0)),
            Button("К сайтам",()=>c.Navigate("media.video:sites.home"),"flat"));
    }
    ViewNode Queue(IExtensionContext c)=>Column(Text("Загрузки","h1"),Text("Последовательная очередь · одно активное задание","muted"),
        Frame(Text(added?title:"Sintel","title"),Text(job,"status"),Progress(added?0:42,added?"Ожидает своей очереди":"420 МБ из 1 ГБ · 3 МБ/с · осталось 3 минуты"),
        Row(Button(job=="На паузе"?"Продолжить":"Пауза",()=>{job=job=="На паузе"?"Загружается":"На паузе";c.Refresh();}),
        Button("Отменить",()=>c.ShowDialog("Отменить загрузку?",Column(Text("Готовые видео останутся в медиатеке. Временные данные можно удалить отдельно."),Button("Отменить задание",()=>{job="Отменено";c.CloseDialog();c.Refresh();},"primary"))))),
        Button("Показать ожидание сети",()=>{job="Ожидает сеть";c.Refresh();},"flat"),
        job=="Ожидает сеть"?Button("Повторить после подключения",()=>{job="Загружается";c.Refresh();}):Text("Лимиты: загрузка 8 МБ/с / отдача 1 МБ/с","small")),
        Frame(Text("Tears of Steel","h2"),Text("Ожидает завершения предыдущего задания","muted")),
        Frame(Text("Big Buck Bunny","h2"),Text("Готово / проверено / доступно на устройстве","status")),
        Button("Лимиты скорости",()=>c.ShowDialog("Лимиты скорости",Column(Input("Загрузка, МБ/с","8",_=>{}),Input("Отдача, МБ/с","1",_=>{}),Button("Сохранить",c.CloseDialog,"primary")))));
}
