using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Documents;
public sealed class Extension : IExtension {
    readonly ReaderFeature reader=new();
    IReadOnlyList<DocumentInfo> items=[];long generation=-1;bool busy,loaded,reverse;Guid selected;int filePage;Fault? error;
    public void Register(IExtensionRegistrar r){
        reader.Register(r,()=>loaded=false);r.AddSection(new("media.documents:section","Документы","books",20));
        r.AddPage(new("media.documents:home","media.documents:section","Документы",Page){Layout=PageLayout.Workspace});
        r.AddNavigation(new("media.documents:nav","media.documents:section","media.documents:home","Библиотека",10));
    }
    void Load(IDocumentContext context){
        if(busy||context.Documents is not {} service)return;busy=true;
        _=context.Scope.RunAsync(async ct=>{var result=await service.ListAsync(ct);context.Post(()=>{busy=false;loaded=true;if(result.Success){items=result.Value!;error=null;}else error=result.Error;context.Refresh();});});
    }
    static string Count(int count,string one,string few,string many)=>count+" "+(count%100 is >=11 and <=14?many:count%10==1?one:count%10 is >=2 and <=4?few:many);
    void Import(IDocumentContext context){
        if(busy||context.Documents is not {} service)return;
        busy=true;context.Refresh();_ =context.Scope.RunAsync(async ct=>{
            var result=await context.PickDocumentAsync(ct);context.Post(()=>{
                busy=false;if(!result.Success){if(result.Error!.Code!="cancelled")error=result.Error;context.Refresh();return;}
                var candidate=result.Value!;context.Refresh();context.ShowDialog("Импорт документа",Column(Text(candidate.Title,"title"),Text(candidate.Format.ToUpperInvariant()+" · "+(candidate.Bytes<1024*1024?Math.Max(1,candidate.Bytes/1024d).ToString("0.##")+" КБ":(candidate.Bytes/1024d/1024).ToString("0.##")+" МБ"),"metric"),
                    Text("В библиотеку будет добавлена отдельная копия. Исходный файл сохранится.","muted"),
                    Button("Добавить в библиотеку",()=>{
                        if(busy)return;busy=true;context.CloseDialog();context.Refresh();_ =context.Scope.RunAsync(async stop=>{
                            var imported=await service.ImportAsync(candidate.Id,candidate.Digest,stop);context.Post(()=>{busy=false;if(imported.Success){loaded=false;Load(context);}else{error=imported.Error;context.Refresh();}});
                        });
                    },"primary",candidate.Blockers.Count==0),Button("Отмена",context.CloseDialog)));
            });
        });
    }
    ViewNode Page(IExtensionContext raw){
        if(raw is not IDocumentContext c||c.Documents==null)return Column(Text("Документы","h1"),Text("Каталог документов недоступен.","status"));
        if(generation!=c.Scope.Generation){generation=c.Scope.Generation;loaded=false;busy=false;items=[];error=null;}
        if(!loaded&&!busy)Load(c);
        var sorted=items.Where(i=>i.Title.Contains(c.Search,StringComparison.CurrentCultureIgnoreCase)).OrderBy(i=>i.Title,StringComparer.CurrentCultureIgnoreCase);var visible=(reverse?sorted.Reverse():sorted).ToArray();
        var current=visible.FirstOrDefault(i=>i.Id==selected)??visible.FirstOrDefault();selected=current?.Id??Guid.Empty;
        ViewNode Icon(string label,string icon,Action action)=>Button(label,action,enabled:!busy) with{Icon=icon};
        var header=Row(Text("Документы","section"),Icon("Изменить сортировку документов","arrows-sort",()=>{reverse=!reverse;c.Refresh();}),Icon("Добавить документ","plus",()=>Import(c)),Icon("Обновить документы","refresh",()=>{Load(c);c.Refresh();}));
        void Open(DocumentInfo item)=>c.Navigate("media.documents:reader.page",new Dictionary<string,string>{{"id",item.Id.ToString()}});
        ViewNode content;
        if(!loaded)content=Column(Text("Читаем библиотеку…","status"));
        else if(visible.Length==0)content=Column(Text(items.Count==0?"Добавьте первый документ":"Ничего не найдено","section"),Text("PDF, EPUB и FB2","supporting"),Button("Добавить документ",()=>Import(c),"primary",!busy));
        else{
            filePage=Math.Clamp(filePage,0,(visible.Length-1)/100);
            content=new(ViewKind.Catalog){Children=visible.Skip(filePage*100).Take(100).Select(item=>new ViewNode(ViewKind.MediaCard){Text=item.Title,Style=item.Id==selected?"active":"flat",Arguments=new Dictionary<string,string>{{"id",item.Id.ToString("N")},{"content","document"},{"format",item.Format.ToUpperInvariant()},{"caption",item.Format.ToUpperInvariant()+(item.Sections>0?" · "+item.Sections+(item.Format=="pdf"?" стр.":" разд."):"")},{"badge",item.Heads.Count>1?"Несколько версий":item.Position==null?"":"Начато · "+(item.Position.Section+1)}},Click=()=>{selected=item.Id;c.Refresh();},Activate=()=>Open(item)}).ToArray()};
            if(visible.Length>100)content=Column(content,Row(Button("Предыдущие документы",()=>{filePage--;c.Refresh();},enabled:filePage>0),Button("Следующие документы",()=>{filePage++;c.Refresh();},enabled:(filePage+1)*100<visible.Length)));
        }
        if(error!=null)content=Column(Text(error.Message,"error"),content);
        var inspector=current==null?Text("Выберите документ","section"):Column(Text(current.Title,"title"),Text(current.Format.ToUpperInvariant(),"label"),
            Button(current.Position==null?"Читать":"Продолжить чтение",()=>Open(current),"primary",!busy),
            Text("Документ","section"),Text(current.Sections>0?(current.Format=="pdf"?Count(current.Sections,"страница","страницы","страниц"):Count(current.Sections,"раздел","раздела","разделов")):"Количество страниц станет доступно после открытия.","supporting"),
            Text(current.Position==null?"Ещё не открыт":"Начато · "+(current.Format=="pdf"?"страница ":"раздел ")+(current.Position.Section+1),"status"),
            Text("Закладки","section"),Text(current.Bookmarks.Count==0?"Пока нет закладок":Count(current.Bookmarks.Count,"закладка","закладки","закладок"),"supporting"),
            Text("Версии","section"),Text(Count(current.Revisions.Count,"версия","версии","версий")+(current.Heads.Count>1?" · Есть параллельные изменения":""),"supporting"),
            current.Availability==null?Text("Копия доступна на устройстве","status"):Text(current.Availability.Message,"status"));
        return new(ViewKind.Workspace){Children=[header,content,inspector],Arguments=new Dictionary<string,string>{{"summary",Count(visible.Length,"документ","документа","документов")+" · PDF, EPUB и FB2"}}};
    }
}
