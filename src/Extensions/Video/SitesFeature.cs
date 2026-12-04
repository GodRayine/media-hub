using System.Text;
using System.Text.Json;
using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Video;
internal sealed class SitesFeature {
    const string Home="media.video:sites.home",Section="media.video:section",Storage="sites.v1";
    sealed record Site(Guid Id,string Name,string Url);
    List<Site> sites=[];string name="",address="",error="";Guid? editing;long generation=-1;bool loaded,busy,formOpen;
    public void Register(IExtensionRegistrar r){
        r.AddNavigation(new("media.video:sites.nav",Section,Home,"Сайты",20));
        r.AddPage(new(Home,Section,"Мои сайты",Page));
    }
    static void RefreshSites(IExtensionContext c){if(c is not IDownloadExtensionContext location||location.CurrentPage==Home)c.Refresh();}
    void Bind(IExtensionContext c){
        if(c is not ISourceExtensionContext bridge){loaded=true;return;}
        var scope=bridge.Scope;if(generation==scope.Generation)return;
        generation=scope.Generation;sites=[];loaded=false;busy=false;formOpen=false;error="";editing=null;name="";address="";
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
        if(Encoding.UTF8.GetByteCount(json)>60*1024){error="Список ссылок слишком большой. Сократите адреса или удалите ненужные закладки.";if(formOpen)Form(c);else c.Refresh();return;}
        busy=true;error="";if(formOpen)Form(c);else c.Refresh();var scope=bridge.Scope;
        _=scope.RunAsync(async ct=>{
            string failure="";try{await scope.State.WriteAsync(Storage,json,ct);}
            catch(OperationCanceledException)when(ct.IsCancellationRequested){return;}
            catch(Exception e)when(e is not OutOfMemoryException){failure="Не удалось сохранить сайты. Ваш ввод сохранён на экране; повторите попытку.";}
            bridge.Post(()=>{busy=false;error=failure;if(failure.Length==0){sites=next;editing=null;name="";address="";if(formOpen){formOpen=false;c.CloseDialog();}}else if(formOpen)Form(c);RefreshSites(c);});
        });
    }
    void Submit(IExtensionContext c){
        if(!WebAddress.TryNormalize(address,out var url)){error="Введите HTTP- или HTTPS-ссылку на сайт, например example.org. Без логина и пароля в адресе.";Form(c);return;}
        var title=name.Trim();if(title.Length==0)title=new Uri(url).Host;
        if(title.Length>120||title.Any(char.IsControl)){error="Название должно содержать от 1 до 120 символов без управляющих знаков.";Form(c);return;}
        if(sites.Any(s=>s.Id!=editing&&s.Url==url)){error="Этот адрес уже есть в списке сайтов.";Form(c);return;}
        if(editing==null&&sites.Count>=64){error="Можно сохранить до 64 сайтов.";Form(c);return;}
        var next=sites.ToList();var site=new Site(editing??Guid.NewGuid(),title,url);int index=next.FindIndex(s=>s.Id==editing);if(index>=0)next[index]=site;else next.Add(site);Save(c,next);
    }
    void Edit(IExtensionContext c,Site? site=null){formOpen=true;editing=site?.Id;name=site?.Name??"";address=site?.Url??"";error="";Form(c);}
    void Form(IExtensionContext c)=>c.ShowDialog(editing==null?"Добавить сайт":"Изменить сайт",Column(
        Input("Ссылка на сайт",address,v=>address=v),Input("Название сайта (необязательно)",name,v=>name=v),
        error.Length>0?Text(error,"error"):Column(),busy?Text("Сохраняем ссылку…","status"):Column(),
        Button(editing==null?"Добавить сайт":"Сохранить сайт",()=>Submit(c),"primary",loaded&&!busy),
        Button("Отмена",()=>{formOpen=false;editing=null;name="";address="";error="";c.CloseDialog();})));
    ViewNode Page(IExtensionContext c){
        Bind(c);var rows=new List<ViewNode>{Text("Мои сайты","h1"),Button("Добавить сайт",()=>Edit(c),"primary",loaded&&!busy) with{Icon="plus"}};
        if(busy)rows.Add(Text("Сохраняем список сайтов…","status"));else if(!loaded&&error.Length==0)rows.Add(Text("Читаем список сайтов…","status"));
        if(error.Length>0&&!formOpen)rows.Add(Text(error,"error"));
        if(loaded&&sites.Count==0)rows.Add(Frame(Text("Сайтов пока нет","h2"),Text("Добавьте нужный сайт обычной ссылкой.","muted")));
        foreach(var site in sites.Where(s=>string.IsNullOrWhiteSpace(c.Search)||(s.Name+" "+s.Url).Contains(c.Search,StringComparison.CurrentCultureIgnoreCase))){
            rows.Add(Frame(Text(site.Name,"title"),Text(site.Url,"small"),Row(
                Button("Открыть "+site.Name,()=>{if(c is IExternalLinkContext links)links.OpenExternal(site.Url);else c.Notify("Открытие внешних ссылок недоступно в этом хосте.");},"primary",!busy) with{Icon="external-link"},
                Button("Изменить "+site.Name,()=>Edit(c,site),enabled:!busy) with{Icon="pencil"},
                Button("Удалить "+site.Name,()=>c.ShowDialog("Удалить сайт?",Column(Text(site.Name,"title"),Text("Удалится только сохранённая ссылка. Файлы медиатеки и загрузки сохранятся.","muted"),Row(Button("Отмена",()=>c.CloseDialog(),"primary"),Button("Удалить ссылку",()=>{c.CloseDialog();Save(c,sites.Where(s=>s.Id!=site.Id).ToList());})))),enabled:!busy) with{Icon="trash"})));
        }
        return Column(rows.ToArray());
    }
}
