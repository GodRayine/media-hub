using Avalonia;
using Avalonia.Controls;
using MediaHub.Extensibility;
using MediaHub.Hosting;
namespace MediaHub.Desktop;

// Rendering belongs to the host, features remain registered extensions. Both
// desktop and Android can render the same inert extension tree/reader.
interface IViewHost {
    double BodyWidth {get;}
    Visual Surface {get;}
    bool Touch {get;}
    bool LibraryDetails {get;set;}
    ExtensionRegistry Registry {get;}
    IExtensionContext Context(string owner);
    void Guard(Action action);
    void Summary(string value);
    Control? NavigationControl()=>null;
    void WorkspaceBack(Control owner,Func<bool>? handler){}
    Control Player(ViewNode node,IExtensionContext context);
    Control Reader(ViewNode node,IExtensionContext context);
}
