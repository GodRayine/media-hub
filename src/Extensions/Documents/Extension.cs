using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Documents;

public sealed class Extension : IExtension {
    readonly ReaderFeature reader=new();
    public void Register(IExtensionRegistrar r) {
        reader.Register(r);
        r.AddSection(new("media.documents:section","Документы","books",20));
        r.AddPage(new("media.documents:home","media.documents:section","Документы",c=>Column(
            Text("Документы","h1"),Text("Книги, заметки и сохранённые версии.","muted"),
            Grid(c.Compact?1:2,Book("journal","Экспедиционный журнал","PDF / страница 18 из 64"),Book("north","Северный маршрут","EPUB / глава 3")),
            Text("Библиотека и чтение входят в расширение Документы. Здесь показаны демонстрационные материалы.","small"))));
        r.AddNavigation(new("media.documents:nav","media.documents:section","media.documents:home","Библиотека",10));
    }
    static ViewNode Book(string id,string title,string info)=>Frame(Text(title,"title"),Text(info,"muted"),
        Actions("documents.read",new Dictionary<string,string> { ["documentId"]=id,["title"]=title },"Чтение недоступно для этого материала"));
}
