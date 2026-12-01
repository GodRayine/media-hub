using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Video;

internal sealed class SitesFeature {
    string site="AniLiberty",query="",address="https://aniliberty.top",state="ready";
    const string Home="media.video:sites.home",Release="media.video:sites.release",Browser="media.video:sites.browser",Section="media.video:section";
    public void Register(IExtensionRegistrar r) {
        r.AddNavigation(new("media.video:sites.nav",Section,Home,"Сайты",20));
        r.AddPage(new(Home,Section,"Сайты для видео",Page));
        r.AddPage(new(Release,Section,"Релиз",c=>Column(Button("К результатам",()=>c.Navigate(Home),"flat"),
            Grid(2,Image("spring","Spring — постер",280),Column(Text("Spring","display"),Text("Blender / 2019 / 8 минут","muted"),
            Text("История пастушки и её собаки, которым предстоит встретить древних духов весны."),
            Text("Источник: выбранный сайт. Перед загрузкой проверьте качество, файлы и папку.","muted"),
            Actions("video.download.plan",new Dictionary<string,string>{{"title","Spring"},{"source",site}}))))));
        r.AddPage(new(Browser,Section,"Браузер",BrowserPage));
    }
    ViewNode Page(IExtensionContext c) {
        var result=state switch {
            "loading"=>Frame(Text("Ищем на выбранном сайте…","status"),Button("Отменить поиск",()=>{state="ready";c.Refresh();})),
            "offline"=>Frame(Text("Сайт недоступен","h2"),Text("Проверьте сеть. Локальные видео по-прежнему доступны.","error"),Button("Повторить",()=>{state="results";c.Refresh();})),
            "empty"=>Frame(Text("Ничего не найдено","h2"),Text("Попробуйте другое название или выберите другой сайт.","muted")),
            "results"=>Frame(Grid(2,Image("spring","Постер Spring",120),Column(Text("Spring","title"),Text("2019 / фильм / Blender","muted"),Button("Открыть релиз",()=>c.Navigate(Release),"primary")))),
            _=>Frame(Text("Выберите сайт и введите название","h2"),Text("Поиск на сайте отделён от поиска по вашей медиатеке.","muted"))
        };
        return Column(Text("Сайты для видео","h1"),Text("Поиск и просмотр внутри видеомодуля.","muted"),
            Select("Сайт",["AniLiberty","Сайт с ручным выбором"],site,s=>{site=s;state="ready";c.Refresh();}),
            Input("Название на сайте",query,s=>query=s),Row(Button("Найти",()=>{state=string.IsNullOrWhiteSpace(query)?"empty":"results";c.Refresh();},"primary"),Button("Открыть сайт",()=>c.Navigate(Browser))),
            result,Row(Button("Показать ожидание",()=>{state="loading";c.Refresh();},"flat"),Button("Показать офлайн",()=>{state="offline";c.Refresh();},"flat")));
    }
    ViewNode BrowserPage(IExtensionContext c)=>Column(Text("Просмотр сайта","h1"),
        Input("Адрес сайта",address,s=>address=s),Row(Button("Перейти",()=>{if(!Uri.TryCreate(address,UriKind.Absolute,out var uri)||uri.Scheme!="https")c.ShowDialog("Не удалось открыть адрес",Column(Text("Укажите полный адрес HTTPS.","error"),Button("Вернуться к адресу",c.CloseDialog,"primary")));else c.Refresh();},"primary"),Button("К поиску",()=>c.Navigate(Home),"flat")),
        Frame(Text(site,"h2"),Text(address,"small"),Image("spring","Spring — материал на странице сайта",220),Text("Spring / Blender Open Movie","h2"),Text("Выберите материал на странице. Ссылка на файл передаётся в план загрузки после вашего действия.","muted"),Actions("video.download.plan",new Dictionary<string,string>{{"title","Spring"},{"source",site}})),
        Text("Предпросмотр страницы. Внешние сайты в этом макете не загружаются.","small"));
}
