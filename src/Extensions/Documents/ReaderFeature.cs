using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Documents;
internal sealed class ReaderFeature {
    public void Register(IExtensionRegistrar r){
        r.AddAction(new("media.documents:reader.open","documents.read","Открыть документ",(c,a)=>c.Navigate("media.documents:reader.page",a),Style:"primary"));
        r.AddPage(new("media.documents:reader.page","media.documents:section","Чтение",c=>Column(Text("Чтение документа","h1"),
            Frame(Text("Средство чтения ещё не подключено","h2"),Text("Содержимое, страницы, закладки и версии появятся после открытия настоящего документа.","muted")),Button("К документам",()=>c.Navigate("media.documents:home")))));
    }
}
