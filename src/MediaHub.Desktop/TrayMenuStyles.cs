using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Styling;
namespace MediaHub.Desktop;

// Avalonia 12.1.6 Win32 TrayIcon creates this named Window and a managed
// MenuFlyoutPresenter. Keep these styles confined to our own tray popup.
static class TrayMenuStyles {
    internal const string PopupName="AvaloniaTrayPopupRoot_Media Hub";
    public static void Install(Avalonia.Application app){
        var root=new Style(s=>s.OfType<Window>().Name(PopupName));
        root.Setters.Add(new Setter(TemplatedControl.FontSizeProperty,13d));app.Styles.Add(root);
        var presenter=new Style(s=>s.OfType<Window>().Name(PopupName).Descendant().OfType<MenuFlyoutPresenter>());
        presenter.Setters.Add(new Setter(TemplatedControl.FontSizeProperty,13d));
        presenter.Setters.Add(new Setter(TemplatedControl.PaddingProperty,new Thickness(4)));app.Styles.Add(presenter);
        var item=new Style(s=>s.OfType<Window>().Name(PopupName).Descendant().OfType<MenuItem>());
        item.Setters.Add(new Setter(TemplatedControl.FontSizeProperty,13d));
        item.Setters.Add(new Setter(Layoutable.MinHeightProperty,28d));
        item.Setters.Add(new Setter(TemplatedControl.PaddingProperty,new Thickness(12,4)));app.Styles.Add(item);
    }
}
