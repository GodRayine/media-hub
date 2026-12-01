using Avalonia.Controls;
using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
namespace MediaHub.Desktop;
public sealed partial class ShellWindow {
    BrowserWorkspace? browserWorkspace;
    bool IsWorkspace=>Registry.Pages.FirstOrDefault(p=>p.Contribution.Id==pageId)?.Contribution.Layout==PageLayout.Workspace;
    internal Control Browser(IExtensionContext context,ViewNode node){
        if(context is not ISourceExtensionContext bridge||!bridge.Scope.Allows(new(Right.SourceBrowser,"web")))return Ui.Text("Нет доступа к встроенному браузеру.","error");
        if(node.Value.Length>0&&!WebAddress.TryNormalize(node.Value,out _))return Ui.Text("Некорректный адрес сайта.","error");
        if(options.ManagedLifetime&&options.EnableNativeBrowser&&!OperatingSystem.IsWindows())return Ui.Text("Браузер этой сборки доступен на Windows.","muted");
        if(browserWorkspace!=null&&!browserWorkspace.IsCurrent){browserWorkspace.Dispose();browserWorkspace=null;}
        browserWorkspace??=new BrowserWorkspace(bridge,options.ProfileRoot,options.ManagedLifetime&&options.EnableNativeBrowser&&OperatingSystem.IsWindows(),
            value=>node.Change?.Invoke(value),()=>Navigate("media.video:sites.home"),()=>Navigate("media.video:downloads.home"),error=>_ = ReportErrorAsync("browser.failed",error));
        browserWorkspace.IsVisible=true;browserWorkspace.OpenRequested(node.Value,browserOpened||!options.ManagedLifetime);return browserWorkspace;
    }
    void DetachBrowser(){
        if(browserWorkspace?.Parent is ContentControl content)content.Content=null;
        else if(browserWorkspace?.Parent is Panel panel)panel.Children.Remove(browserWorkspace);
        if(browserWorkspace!=null&&!browserWorkspace.IsCurrent){browserWorkspace.Dispose();browserWorkspace=null;}
    }
    void ParkBrowser(){
        if(browserWorkspace!=null&&browserWorkspace.Parent==null&&layers!=null){browserWorkspace.IsVisible=false;layers.Children.Insert(0,browserWorkspace);}
    }
}
