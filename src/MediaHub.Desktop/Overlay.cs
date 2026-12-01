using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
namespace MediaHub.Desktop;

public sealed partial class ShellWindow {
    Action? overlayClosed;
    Grid? overlay;Border? overlayCard;IInputElement? returnFocus;
    void ShowOverlay(string title,Control body,string closeLabel="Закрыть",string closeStyle="flat") {
        CloseOverlay(false);
        if(localPlayer!=null){_ =GuardAsync(localPlayer.PauseAsync);localPlayer.SurfaceVisible(false);}
        returnFocus=FocusManager?.GetFocusedElement();
        var close=Ui.Button(closeLabel,()=>CloseOverlay(),closeStyle);
        Control header;
        if(compact||Ui.Scale>1){header=Ui.Column(12,Ui.Text(title,"h2"),close);}
        else {var row=new Grid{ColumnDefinitions=new ColumnDefinitions("*,Auto")};row.Children.Add(Ui.Text(title,"h2"));Grid.SetColumn(close,1);row.Children.Add(close);header=row;}
        var scroll=new ScrollViewer{Content=Ui.Column(24,header,body),HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
        overlayCard=Ui.Box(scroll,"surface",compact?16:24);overlayCard.HorizontalAlignment=HorizontalAlignment.Center;overlayCard.VerticalAlignment=VerticalAlignment.Center;overlayCard.Focusable=true;overlayCard.CornerRadius=new CornerRadius(16);
        Avalonia.Automation.AutomationProperties.SetName(overlayCard,title);KeyboardNavigation.SetTabNavigation(overlayCard,KeyboardNavigationMode.Cycle);
        overlay=new Grid{Background=new SolidColorBrush(Color.Parse(AppTheme.Dark?"#D1070A0D":"#B817202A"))};overlay.Children.Add(overlayCard);UpdateOverlaySize();
        if(screen!=null){screen.IsEnabled=false;}if(fullscreenPlayer!=null)fullscreenPlayer.IsEnabled=false;layers!.Children.Add(overlay);
        Dispatcher.UIThread.Post(()=>overlayCard?.GetVisualDescendants().OfType<Control>().FirstOrDefault(c=>c.IsEnabled&&c is ComboBox or TextBox or Button)?.Focus());
    }
    void UpdateOverlaySize(){if(overlayCard==null)return;overlayCard.Width=Math.Max(280,Math.Min(560,ClientSize.Width-32));overlayCard.MaxHeight=Math.Max(240,ClientSize.Height-48);}
    void CloseOverlay(bool restore=true){localPlayer?.SurfaceVisible(true);var callback=overlayClosed;overlayClosed=null;callback?.Invoke();closePromptOpen=false;if(overlay!=null)layers?.Children.Remove(overlay);overlay=null;overlayCard=null;if(screen!=null){screen.IsEnabled=true;}if(fullscreenPlayer!=null)fullscreenPlayer.IsEnabled=true;if(restore)returnFocus?.Focus();returnFocus=null;}
}
