using System.Text;
using System.Text.Json;
using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Video;
internal sealed class SitesFeature {
    const string Home="media.video:sites.home",BrowserPage="media.video:sites.browser",Section="media.video:section",Storage="sites.v1";
    sealed record Site(Guid Id,string Name,string Url);
    List<Site> sites=[];string name="",address="",error="";Guid? editing;long generation=-1;bool loaded,busy;
    public void Register(IExtensionRegistrar r){
        r.AddNavigation(new("media.video:sites.nav",Section,Home,"Сайты",20));
        r.AddNavigation(new("media.video:browser.nav",Section,BrowserPage,"Браузер",22));
        r.AddPage(new(Home,Section,"Мои сайты",Page));
        r.AddPage(new(BrowserPage,Section,"Браузер",c=>Column(Text("Браузер","h1"),Button("К моим сайтам",()=>c.Navigate(Home),"flat"),V.WebBrowser(c.Arguments.GetValueOrDefault("url",""),url=>c.Navigate("media.video:downloads.plan",new Dictionary<string,string>{{"address",url}})))));
    }
    static void RefreshSites(IExtensionContext c){if(c is not IDownloadExtensionContext location||location.CurrentPage==Home)c.Refresh();}
    void Bind(IExtensionContext c){
        if(c is not ISourceExtensionContext bridge){loaded=true;return;}
        var scope=bridge.Scope;if(generation==scope.Generation)return;
        generation=scope.Generation;sites=[];loaded=false;busy=false;error="";editing=null;name="";address="";
        _=scope.RunAsync(async ct=>{
            List<Site> restored=[];string failure="";
            try{var json=await scope.State.ReadAsync(Storage,ct);if(json!=null){restored=JsonSerializer.Deserialize<List<Site>>(json)??throw new InvalidDataException();Validate(restored);}}
            catch(OperationCanceledException)when(ct.IsCancellationRequested){return;}
            catch(Exception e)when(e is not OutOfMemoryException){restored=[];failure="Не удалось прочитать список сайтов. Сохранённые данные оставлены без изменений.";}
            bridge.Post(()=>{sites=restored;error=failure;loaded=failure.Length==0;RefreshSites(c);});
        });
    }
    static void Validate(List<Site> entries){
        if(entries.Count>64||entries.Select(s=>s.Id).Distinct().Count()!=entries.Count||entries.Select(s=>s.Url).Distinct(StringComparer.Ordinal).Count()!=entries.Count)throw new InvalidDataException();
        foreach(var s in entries)if(s.Id==Guid.Empty||s.Name.Length is 0 or >120||s.Name.Any(char.IsControl)||!WebAddress.TryNormalize(s.Url,out var url)||url!=s.Url)throw new InvalidDataException();
    }
    void Save(IExtensionContext c,List<Site> next){
        if(!loaded||busy)return;
        if(c is not ISourceExtensionContext bridge){error="Для сохранения сайтов нужен профиль приложения.";c.Refresh();return;}
        var json=JsonSerializer.Serialize(next);
        if(Encoding.UTF8.GetByteCount(json)>60*1024){error="Список ссылок слишком большой. Сократите адреса или удалите ненужные закладки.";c.Refresh();return;}
        busy=true;error="";c.Refresh();var scope=bridge.Scope;
        _=scope.RunAsync(async ct=>{
            string failure="";try{await scope.State.WriteAsync(Storage,json,ct);}
            catch(OperationCanceledException)when(ct.IsCancellationRequested){return;}
            catch(Exception e)when(e is not OutOfMemoryException){failure="Не удалось сохранить сайты. Ваш ввод сохранён на экране; повторите попытку.";}
            bridge.Post(()=>{busy=false;error=failure;if(failure.Length==0){sites=next;editing=null;name="";address="";}RefreshSites(c);});
        });
    }
    void Submit(IExtensionContext c){
        if(!WebAddress.TryNormalize(address,out var url)){error="Введите HTTP- или HTTPS-ссылку на сайт, например example.org. Без логина и пароля в адресе.";c.Refresh();return;}
        var title=name.Trim();if(title.Length==0)title=new Uri(url).Host;
        if(title.Length>120||title.Any(char.IsControl)){error="Название должно содержать от 1 до 120 символов без управляющих знаков.";c.Refresh();return;}
        if(sites.Any(s=>s.Id!=editing&&s.Url==url)){error="Этот адрес уже есть в списке сайтов.";c.Refresh();return;}
        if(editing==null&&sites.Count>=64){error="Можно сохранить до 64 сайтов.";c.Refresh();return;}
        var next=sites.ToList();var site=new Site(editing??Guid.NewGuid(),title,url);int index=next.FindIndex(s=>s.Id==editing);if(index>=0)next[index]=site;else next.Add(site);Save(c,next);
    }
    ViewNode Page(IExtensionContext c){
        Bind(c);var rows=new List<ViewNode>{Text("Мои сайты","h1"),Text("Сохраните ссылку и открывайте сайт во встроенном браузере. Код и установка расширения не нужны.","muted"),
            Text(editing==null?"Добавить сайт":"Изменить сайт","h2"),Input("Ссылка на сайт",address,v=>address=v),Input("Название сайта (необязательно)",name,v=>name=v),
            Row(Button(editing==null?"Добавить сайт":"Сохранить сайт",()=>Submit(c),"primary",loaded&&!busy),Button("Отмена редактирования",()=>{editing=null;name="";address="";error="";c.Refresh();},"flat",!busy))};
        if(busy)rows.Add(Text("Сохраняем список сайтов…","status"));else if(!loaded&&error.Length==0)rows.Add(Text("Читаем список сайтов…","status"));
        if(error.Length>0)rows.Add(Text(error,"error"));
        if(loaded&&sites.Count==0)rows.Add(Frame(Text("Сайтов пока нет","h2"),Text("Добавьте любой сайт по ссылке или откройте пустой браузер.","muted")));
        foreach(var site in sites.Where(s=>string.IsNullOrWhiteSpace(c.Search)||(s.Name+" "+s.Url).Contains(c.Search,StringComparison.CurrentCultureIgnoreCase))){
            rows.Add(Frame(Text(site.Name,"title"),Text(site.Url,"small"),Row(
                Button("Открыть "+site.Name,()=>c.Navigate(BrowserPage,new Dictionary<string,string>{{"url",site.Url}}),"primary",!busy),
                Button("Изменить "+site.Name,()=>{editing=site.Id;name=site.Name;address=site.Url;error="";c.Refresh();},enabled:!busy),
                Button("Удалить "+site.Name,()=>c.ShowDialog("Удалить сайт?",Column(Text(site.Name,"title"),Text("Удалится только сохранённая ссылка. Файлы медиатеки и загрузки сохранятся.","muted"),Row(Button("Отмена",()=>c.CloseDialog(),"primary"),Button("Удалить ссылку",()=>{c.CloseDialog();Save(c,sites.Where(s=>s.Id!=site.Id).ToList());})))),enabled:!busy))));
        }
        rows.Add(Button("Открыть пустой браузер",()=>c.Navigate(BrowserPage)));return Column(rows.ToArray());
    }
}
