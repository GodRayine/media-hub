using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;

namespace MediaHub.Hosting;

public sealed class SourceExtension(PackageActivation package) : IExtension,IFeatureLifecycle {
    readonly PackageManifest manifest=package.Manifest;
    IManagedCapabilityScope? scope;SourceHttpBroker? broker;JsonScript? script;
    string query="",notice="";bool busy;Page<SearchItem>? results;SourceReleaseDetails? details;IReadOnlyList<SourceLink> links=[];
    string Home=>manifest.Id+":home";
    public void Register(IExtensionRegistrar r){
        if(r is not ISourceExtensionRegistrar sources)throw new InvalidOperationException("UI API1.15 required");
        sources.AddSource(new(manifest.Id,_=>new ScriptSourceProvider(manifest.Id,script??throw new InvalidOperationException("Source not started"),broker??throw new InvalidOperationException("Source not started"),scope!)));
        r.AddPage(new(Home,"media.video:section",manifest.Name,Page));r.AddNavigation(new(manifest.Id+":nav","media.video:section",Home,manifest.Name,70));
    }
    public async ValueTask StartAsync(ICapabilityScope value,CancellationToken ct){
        scope=(IManagedCapabilityScope)value;var consent=package.Installed.Selected.Consent;
        script=new(await PackageAssets.ScriptAsync(package,ct));
        broker=new(consent.NetworkDomains,scope.Stopping,()=>scope.IsCurrent&&scope.Allows(new(Right.SourceHttp,manifest.Id)));
        query="";notice="";busy=false;results=null;details=null;links=[];
    }
    public async ValueTask StopAsync(CancellationToken ct){if(broker!=null)await broker.DisposeAsync();broker=null;script=null;scope=null;}
    void Run(ISourceExtensionContext c,Func<ISourceProvider,CancellationToken,Task> work){
        if(busy)return;busy=true;notice="";c.Refresh();
        _=c.Scope.RunAsync(async ct=>{
            try{await work(c.GetSource(manifest.Id),ct);}
            catch(OperationCanceledException){c.Post(()=>notice="Запрос отменён.");}
            catch(Exception e)when(e is not OutOfMemoryException){c.Post(()=>notice=e is PackageException pe?pe.Message:"Не удалось получить данные источника. Проверьте разрешения и повторите запрос.");}
            finally{c.Post(()=>{busy=false;c.Refresh();});}
        });
    }
    static T Value<T>(Result<T> result)=>result.Success?result.Value!:throw new PackageException(result.Error!.Code,result.Error.Message);
    ViewNode Page(IExtensionContext context){
        if(context is not ISourceExtensionContext c)return Text("Источнику нужен UI API1.15.","error");
        var rows=new List<ViewNode>{Text(manifest.Name,"page")};
        if(details!=null){
            rows.Add(Button("К результатам",()=>{details=null;links=[];c.Refresh();},"flat"));rows.Add(Text(details.Title,"title"));if(!string.IsNullOrWhiteSpace(details.Description))rows.Add(Text(details.Description));
            foreach(var entry in links){var link=entry;var actions=new List<ViewNode>();
                actions.Add(Button("Выбрать файлы",()=>c.Navigate("media.video:downloads.plan",new Dictionary<string,string>{{"address",link.Address}}),"primary",!busy));
                if(c is IExternalLinkContext external&&c.Scope.Allows(new(Right.OpenExternalLink,"web"))&&WebAddress.TryNormalize(link.Address,out var web))actions.Add(Button("Открыть ссылку",()=>external.OpenExternal(web),enabled:!busy));
                rows.Add(Frame(Text(link.Label,"section"),Row(actions.ToArray())));
            }
            if(links.Count==0)rows.Add(Text("Источник не предоставил ссылок для этой карточки.","supporting"));
        }else{
            rows.Add(Input("Поиск по каталогу",query,v=>query=v));
            void Search(string? cursor){string text=query.Trim();if(text.Length==0){notice="Введите название или часть названия.";c.Refresh();return;}
                Run(c,async(source,ct)=>{var page=Value(await source.SearchAsync(new(text,cursor,25),ct));c.Post(()=>results=page);});}
            rows.Add(Button("Найти",()=>Search(null),"primary",!busy));
            if(results!=null){
                if(results.Items.Count==0)rows.Add(Text("Ничего не найдено. Измените запрос.","status"));
                foreach(var entry in results.Items){var item=entry;rows.Add(Frame(Text(item.Title,"section"),string.IsNullOrWhiteSpace(item.Description)?Column():Text(item.Description,"supporting"),Button("Открыть карточку",()=>Run(c,async(source,ct)=>{
                    if(source is not ISourceDetails release||source is not ISourceLinks addresses)throw new PackageException("source-details","Источник не предоставляет карточки и ссылки.");
                    var value=Value(await release.GetReleaseAsync(item.Release,ct));var selected=Value(await addresses.LinksAsync(value.Release,ct));c.Post(()=>{details=value;links=selected;});
                }),enabled:!busy)));}
                if(results.NextCursor!=null)rows.Add(Button("Следующая страница",()=>Search(results.NextCursor),enabled:!busy));
            }
        }
        if(busy)rows.Add(Text("Получаем данные…","status"));if(notice.Length>0)rows.Add(Text(notice,"error"));return Column(rows.ToArray());
    }
}
