using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace MediaHub.Extensions.Documents;
internal sealed class ReaderFeature {
    public void Register(IExtensionRegistrar r,Action opened){
        r.AddAction(new("media.documents:reader.open","documents.read","Открыть документ",(c,a)=>c.Navigate("media.documents:reader.page",a),Style:"primary"));
        r.AddPage(new("media.documents:reader.page","media.documents:section","Чтение",c=>{opened();return Guid.TryParse(c.Arguments.GetValueOrDefault("id"),out var id)?DocumentReader(id):Column(Text("Выберите документ в библиотеке.","status"),Button("К документам",()=>c.Navigate("media.documents:home")));}){Layout=PageLayout.Workspace});
    }
}
