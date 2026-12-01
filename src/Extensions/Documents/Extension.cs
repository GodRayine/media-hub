using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Documents;
public sealed class Extension : IExtension {
    readonly ReaderFeature reader=new();
    public void Register(IExtensionRegistrar r){
        reader.Register(r);r.AddSection(new("media.documents:section","Документы","books",20));
        r.AddPage(new("media.documents:home","media.documents:section","Документы",c=>Column(Text("Документы","h1"),
            Frame(Text("Документов пока нет","h2"),Text("Добавление, чтение PDF и книг ещё не подключены. Ваша библиотека будет показывать только добавленные файлы.","muted")))));
        r.AddNavigation(new("media.documents:nav","media.documents:section","media.documents:home","Библиотека",10));
    }
}
