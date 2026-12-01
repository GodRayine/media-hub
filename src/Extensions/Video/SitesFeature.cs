using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Video;
internal sealed class SitesFeature {
    readonly SourceSession session=new();
    const string Home="media.video:sites.home",Release="media.video:sites.release",Browser="media.video:sites.browser",Section="media.video:section";
    string selected="";
    public void Register(IExtensionRegistrar r){
        r.AddNavigation(new("media.video:sites.nav",Section,Home,"Сайты",20));
        r.AddPage(new(Home,Section,"Сайты для видео",Page));r.AddPage(new(Release,Section,"Релиз AniLiberty",Detail));
        r.AddPage(new(Browser,Section,"Браузер",c=>Column(Text("Браузер AniLiberty","h1"),Button("К поиску AniLiberty",()=>c.Navigate(Home),"flat"),V.Browser("aniliberty",address=>c.Navigate("media.video:downloads.plan",new Dictionary<string,string>{{"address",address}})))));
    }
    ViewNode Activity(IExtensionContext c,Action? retry=null)=>session.Loading?Frame(Text("Получаем данные AniLiberty…","status"),Button("Отменить запрос",()=>session.Stop(c))):session.Error is {} error?Frame(Text(error.Code=="cancelled"?"Запрос отменён":"Не удалось получить данные","h2"),Text(error.Message,error.Code=="cancelled"?"muted":"error"),Button("Повторить",retry??(()=>session.Search(c)))):Column();
    ViewNode Page(IExtensionContext c){
        session.Bind(c);
        var rows=new List<ViewNode>{Text("Сайты для видео","h1"),Text("AniLiberty","label"),Text("Поиск по настоящему каталогу источника.","muted"),
            Input("Название на сайте",session.Query,value=>session.Query=value),Row(Button("Найти",()=>session.Search(c),"primary"),Button("Открыть каталог",()=>{session.Query="";session.Search(c);}),Button("Браузер",()=>c.Navigate(Browser))),Activity(c)};
        if(!session.Loading&&session.Error==null){
            if(session.Results is null)rows.Add(Frame(Text("Найдите релиз","h2"),Text("Введите название или откройте каталог AniLiberty.","muted")));
            else if(session.Results.Items.Count==0)rows.Add(Frame(Text("Ничего не найдено","h2"),Text("Попробуйте другое название.","muted")));
            else{
                foreach(var item in session.Results.Items)rows.Add(Frame(Button(item.Title,()=>session.Open(c,item.Release),"flat") with{Role="title"},Text("AniLiberty / релиз "+item.Release.ExternalId,"label")));
                if(session.Results.NextCursor is {} next)rows.Add(Button("Следующая страница",()=>session.Search(c,next)));
            }
        }
        return Column(rows.ToArray());
    }
    ViewNode Detail(IExtensionContext c){
        session.Bind(c);var detail=session.Details;var loaded=!session.Loading&&session.Error==null&&detail!=null&&c.Arguments.GetValueOrDefault("releaseId")==detail.Release.ExternalId;
        var rows=new List<ViewNode>{Button("К результатам",()=>c.Navigate(Home),"flat"),Text("Релиз AniLiberty",loaded?"label":"h1"),Activity(c,()=>session.Open(c,new("aniliberty",c.Arguments.GetValueOrDefault("releaseId",""),"")))};
        if(loaded&&detail!=null){
            rows.Add(Text(detail.Title,"display"));if(detail.Year is {} year)rows.Add(Text(year.ToString(),"label"));
            if(!string.IsNullOrWhiteSpace(detail.Description))rows.Add(Text(detail.Description));
            rows.Add(Text("Серии: "+detail.Episodes.Count,"h2"));
            foreach(var ep in detail.Episodes.Skip(session.EpisodePage*25).Take(25))rows.Add(Text(ep.Number.ToString(System.Globalization.CultureInfo.InvariantCulture)+(string.IsNullOrWhiteSpace(ep.Title)?"":" · "+ep.Title)));
            rows.Add(Row(Button("Предыдущие серии",()=>{session.EpisodePage--;c.Refresh();},enabled:session.EpisodePage>0),Button("Следующие серии",()=>{session.EpisodePage++;c.Refresh();},enabled:(session.EpisodePage+1)*25<detail.Episodes.Count)));
            if(detail.Availability is {} blocked)rows.Add(Text(blocked.Message,"error"));
            else if(detail.Options.Count==0)rows.Add(Text("У источника пока нет вариантов торрента.","muted"));
            else{
                var labels=detail.Options.Select(o=>o.Label+" · "+(o.Bytes is {} bytes?(bytes/1024d/1024/1024).ToString("0.##",System.Globalization.CultureInfo.CurrentCulture)+" ГБ":"размер неизвестен")+" · "+o.Id).ToArray();
                if(!labels.Contains(selected))selected=labels[0];
                rows.Add(Text("Варианты источника","h2"));rows.Add(Select("Вариант загрузки",labels,selected,value=>selected=value));
                rows.Add(Text("Реальные файлы и папку можно выбрать на следующем шаге.","muted"));
                rows.Add(Button("К выбору загрузки",()=>c.Navigate("media.video:downloads.plan",new Dictionary<string,string>{{"title",detail.Title},{"releaseId",detail.Release.ExternalId},{"releaseVersion",detail.Release.Version},{"optionId",detail.Options[System.Array.IndexOf(labels,selected)].Id}})));
            }
        }else if(!session.Loading){
            rows.Add(Text("Карточка ещё не загружена.","muted"));
            if(c.Arguments.TryGetValue("releaseId",out var id))rows.Add(Button("Загрузить карточку",()=>session.Open(c,new("aniliberty",id,"")),"primary"));
        }
        return Column(rows.ToArray());
    }
}
