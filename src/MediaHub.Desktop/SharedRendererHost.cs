using Avalonia;
using Avalonia.Controls;
using MediaHub.Extensibility;
namespace MediaHub.Desktop;

public sealed partial class ShellWindow : IViewHost {
    Visual IViewHost.Surface=>this;
    bool IViewHost.Touch=>false;
    bool IViewHost.LibraryDetails {get=>LibraryDetails;set=>LibraryDetails=value;}
    IExtensionContext IViewHost.Context(string owner)=>Context(owner);
    void IViewHost.Guard(Action action)=>Guard(action);
    void IViewHost.Summary(string value)=>Summary(value);
    Control IViewHost.Player(ViewNode node,IExtensionContext context)=>Player(node,context);
    Control IViewHost.Reader(ViewNode node,IExtensionContext context)=>Reader(node,context);
}
