using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MediaHub.Extensibility;
namespace MediaHub.Desktop;

public sealed partial class ShellWindow {
    readonly List<Avalonia.Controls.Presenters.ContentPresenter> modalColors=[];
    (string Page,IReadOnlyDictionary<string,string> Args)? extensionDialog;
    ContentControl? routeDialogBody;
    readonly Stack<(string Page,IReadOnlyDictionary<string,string> Args)> routeBack=new();
    bool buildingRoute,retainingRoute;
    static ViewNode DialogView(ViewNode view)=>view.Kind==ViewKind.Column&&view.Children.FirstOrDefault() is {Kind:ViewKind.Text,Role:"h1" or "page"}?view with{Children=view.Children.Skip(1).ToArray()}:view;
    void ShowRouteDialog(string id,IReadOnlyDictionary<string,string>? args){
        var p=Registry.Pages.FirstOrDefault(p=>p.Contribution.Id==id);if(p==null)return;
        var route=(Page:id,Args:(IReadOnlyDictionary<string,string>)new Dictionary<string,string>(args??new Dictionary<string,string>()));
        extensionDialog=route;var c=Context(p.OwnerId);var body=new ContentControl{Content=renderer.Render(DialogView(p.Contribution.Build(c)),c,480)};
        buildingRoute=true;try{ShowOverlay(p.Contribution.Title,body,"Отмена","primary");}finally{buildingRoute=false;}
        extensionDialog=route;routeDialogBody=body;
    }
    Action? overlayClosed;
    Grid? overlay;Border? overlayCard;IInputElement? returnFocus;
    void ShowOverlay(string title,Control body,string closeLabel="Закрыть",string closeStyle="flat") {
        if(!buildingRoute&&extensionDialog is {} route){routeBack.Push(route);retainingRoute=true;}
        CloseOverlay(false);retainingRoute=false;
        if(localPlayer!=null){_ =GuardAsync(localPlayer.PauseAsync);}
        returnFocus=FocusManager?.GetFocusedElement();
        var close=Ui.Button(closeLabel,()=>CloseOverlay(),closeStyle);
        Control header;
        if(ClientSize.Width<560){header=Ui.Column(12,Ui.Text(title,"h2"),close);}
        else {var row=new Grid{ColumnDefinitions=new ColumnDefinitions("*,Auto")};row.Children.Add(Ui.Text(title,"h2"));Grid.SetColumn(close,1);row.Children.Add(close);header=row;}
        var scroll=Ui.Scroll(Ui.Column(24,header,body));
        overlayCard=Ui.Box(scroll,"surface",compact?16:24);overlayCard.HorizontalAlignment=HorizontalAlignment.Center;overlayCard.VerticalAlignment=VerticalAlignment.Center;overlayCard.Focusable=true;overlayCard.CornerRadius=new CornerRadius(8);
        Avalonia.Automation.AutomationProperties.SetName(overlayCard,title);KeyboardNavigation.SetTabNavigation(overlayCard,KeyboardNavigationMode.Cycle);
        overlay=new Grid{Background=new SolidColorBrush(Color.Parse("#80000000"))};overlay.Children.Add(overlayCard);UpdateOverlaySize();
        if(screen!=null){foreach(var button in screen.GetVisualDescendants().OfType<Button>()){var presenter=button.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().FirstOrDefault(p=>p.Name=="PART_ContentPresenter");if(presenter!=null){presenter.Opacity=1;presenter.Background=button.Background;presenter.Foreground=button.Foreground;presenter.BorderBrush=button.BorderBrush;modalColors.Add(presenter);}}screen.IsEnabled=false;}if(fullscreenPlayer!=null)fullscreenPlayer.IsEnabled=false;layers!.Children.Add(overlay);Motion.Enter(overlayCard);
        Dispatcher.UIThread.Post(()=>overlayCard?.GetVisualDescendants().OfType<Control>().FirstOrDefault(c=>c.IsEnabled&&c is ComboBox or TextBox or Button)?.Focus());
    }
    void UpdateOverlaySize(){if(overlayCard==null)return;overlayCard.Width=Math.Max(280,Math.Min(560,ClientSize.Width-32));overlayCard.MaxHeight=Math.Max(240,ClientSize.Height-48);}
    void CloseOverlay(bool restore=true){extensionDialog=null;routeDialogBody=null;if(!restore&&!buildingRoute&&!retainingRoute)routeBack.Clear();foreach(var p in modalColors){p.ClearValue(Avalonia.Visual.OpacityProperty);p.ClearValue(Avalonia.Controls.Presenters.ContentPresenter.BackgroundProperty);p.ClearValue(Avalonia.Controls.Presenters.ContentPresenter.ForegroundProperty);p.ClearValue(Avalonia.Controls.Presenters.ContentPresenter.BorderBrushProperty);}modalColors.Clear();var callback=overlayClosed;overlayClosed=null;callback?.Invoke();closePromptOpen=false;if(overlay!=null)layers?.Children.Remove(overlay);overlay=null;overlayCard=null;if(screen!=null){screen.IsEnabled=true;}if(fullscreenPlayer!=null)fullscreenPlayer.IsEnabled=true;if(restore)returnFocus?.Focus();returnFocus=null;if(restore&&routeBack.TryPop(out var previous))ShowRouteDialog(previous.Page,previous.Args);}
}
