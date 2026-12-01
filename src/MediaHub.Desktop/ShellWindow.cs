using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using MediaHub.Extensibility;
using MediaHub.Hosting;
namespace MediaHub.Desktop;

public sealed record ShellOptions(string CatalogRoot,string ProfileRoot,bool Diagnostics=true,bool ManagedLifetime=true,bool EnableTray=true) {
    internal bool NativePlayback { get; init; } = true;
    internal string? MediaRoot { get; init; }
}
public sealed partial class ShellWindow : Window {
    public ExtensionRegistry Registry { get; }
    readonly TrustedExtensionLoader loader=new();
    readonly ExtensionPreferences preferences;
    readonly ShellOptions options;
    internal Func<Uri,Task<bool>>? ExternalUriLaunch;
    readonly Stack<(string Page,IReadOnlyDictionary<string,string> Args)> history=new();
    public double BodyWidth=>Math.Max(240,(ClientSize.Width>0?ClientSize.Width:Width)-(compact?32:288));
    readonly ViewRenderer renderer;
    Grid? layers;
    Control? screen;
    ContentControl? pageHost;
    TextBox? searchBox;
    string pageId="",query="",notice="";
    IReadOnlyDictionary<string,string> arguments=new Dictionary<string,string>();
    bool compact;
    int layoutColumns;
    public ShellWindow() : this(LaunchOptions.Current) {}
    public ShellWindow(ShellOptions options) {
        this.options=options;
        InitializeProfile();
        Registry=new(profileStore==null?null:profileStore.ForExtension,grantFactory:owner=>owner=="media.video"?[new(MediaHub.Application.Contracts.Right.DownloadCreate,"local"),new(MediaHub.Application.Contracts.Right.DownloadControl,"local"),new(MediaHub.Application.Contracts.Right.OpenExternalLink,"web"),new(MediaHub.Application.Contracts.Right.Playback,"media"),new(MediaHub.Application.Contracts.Right.FileRead,"import"),new(MediaHub.Application.Contracts.Right.FilePlan,"media"),new(MediaHub.Application.Contracts.Right.FileCommit,"media"),new(MediaHub.Application.Contracts.Right.LibraryRead,"media"),new(MediaHub.Application.Contracts.Right.LibraryWrite,"media")]:[]);
        preferences=new(Path.Combine(options.ProfileRoot,"extensions.json"));
        Title="Media Hub";Width=1440;Height=980;MinWidth=320;MinHeight=320;FontSize=Typography.Size("body");
        WindowDecorations=WindowDecorations.BorderOnly;ExtendClientAreaToDecorationsHint=true;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;renderer=new(this);
        PropertyChanged+=(_,e)=>{if(e.Property==OffScreenMarginProperty&&layers!=null)layers.Margin=OffScreenMargin;if(e.Property==WindowStateProperty)UpdateWindowControls();};
        loader.LoadCatalog(options.CatalogRoot,Registry,OperatingSystem.IsWindows()?"windows":"linux");
        preferences.Load();
        foreach(var status in Registry.Statuses)if(preferences.Enabled.TryGetValue(status.Id,out var enabled))Registry.SetInitialEnabled(status.Id,enabled);
        Registry.Changed+=()=>{void Rebuild(){if(shuttingDown)return;CloseOverlay(false);BuildShell();}if(Avalonia.Threading.Dispatcher.UIThread.CheckAccess())Rebuild();else Avalonia.Threading.Dispatcher.UIThread.Post(Rebuild);};
        Registry.OperationalError+=(id,error)=>{_ = ReportErrorAsync("extension.failed",error);};
        SizeChanged+=(_,_)=>{if(fullscreenPlayer!=null){localPlayer?.Fit(ClientSize.Width-32,ClientSize.Height);UpdateOverlaySize();return;}var next=ClientSize.Width<1040||Ui.Scale>1.5;var cols=(int)(BodyWidth/(240*Ui.Scale));if(next!=compact||cols!=layoutColumns){compact=next;layoutColumns=cols;CloseOverlay(false);BuildShell();}UpdateOverlaySize();};
        AddHandler(KeyDownEvent,(_,e)=>{
            if(e.Key==Key.Escape&&overlay!=null){CloseOverlay();e.Handled=true;}
            else if(e.Key==Key.Escape&&fullscreenPlayer!=null){ExitPlayerFullscreen();BuildShell();e.Handled=true;}
            else if(overlay==null&&localPlayer is {Disposed:false}&&pageId=="media.video:playback.player"&&(e.Key==Key.F11||e.Key==Key.F&&e.KeyModifiers==KeyModifiers.None&&FocusManager?.GetFocusedElement() is not TextBox)){TogglePlayerFullscreen();e.Handled=true;}
            else if(overlay==null&&localPlayer is {Disposed:false}&&pageId=="media.video:playback.player"&&localPlayer.HandlePlaybackKey(e.Key,e.KeyModifiers,FocusManager?.GetFocusedElement()))e.Handled=true;
            else if(e.Key==Key.K&&e.KeyModifiers.HasFlag(KeyModifiers.Control)&&overlay==null){searchBox?.Focus();e.Handled=true;}
            else if(e.Key==Key.F8){SaveSnapshot();e.Handled=true;}
            else if((e.Key==Key.BrowserBack||e.Key==Key.Left&&e.KeyModifiers.HasFlag(KeyModifiers.Alt))&&overlay==null){Back();e.Handled=true;}
        },Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Opened+=async(_,_)=>{if(options.ManagedLifetime)await GuardAsync(InitializeServicesAsync);};
        Closing+=OnClosing;
        Closed+=(_,_)=>{if(!options.ManagedLifetime){Registry.Dispose();loader.Dispose();}};
        RestoreUiState();BuildShell();WriteRuntimeReport();
    }
    public IExtensionContext Context(string owner)=>new ExtensionContext(this,owner);
    public void Guard(Action action){try{action();}catch(Exception e)when(e is not OutOfMemoryException){_ = ShowFailureAsync(e);}}
    void Navigate(string id,IReadOnlyDictionary<string,string>? args=null){
        CloseOverlay(false);
        if(!Registry.Pages.Any(p=>p.Contribution.Id==id)){Notify("Функция недоступна: нужное расширение отключено");return;}
        if(pageId!=id&&pageId.Length>0)history.Push((pageId,arguments));
        pageId=id;arguments=args==null?new Dictionary<string,string>():new Dictionary<string,string>(args);query="";BuildShell();
    }
    void Back(){if(overlay!=null){CloseOverlay();return;}if(history.TryPop(out var previous)){pageId=previous.Page;arguments=previous.Args;BuildShell();}}
    internal void Preview(string id,IReadOnlyDictionary<string,string>? args=null){if(id.StartsWith('@'))HostPage(id);else Navigate(id,args);}
    internal void Present(double scale,bool dark){Ui.Scale=Math.Clamp(scale,1,2);FontSize=Typography.Size("body");AppTheme.Apply(dark);compact=ClientSize.Width<1040||Ui.Scale>1.5;BuildShell();}
    internal bool HasOverlay=>overlay!=null;
    void BuildShell() {
        ExitPlayerFullscreen();
        DetachPlayerForRender();
        CaptureScrollOffset();scrollRestorePending=true;
        if(pageId.Length==0||(!pageId.StartsWith('@')&&!Registry.Pages.Any(p=>p.Contribution.Id==pageId)))
            pageId=Registry.Sections.Select(s=>Registry.Home(s.Contribution.Id)).FirstOrDefault(p=>p!=null)??"@extensions";
        var root=new Grid{ColumnDefinitions=new ColumnDefinitions(compact?"*":"208,*"),Background=AppTheme.Brush("bg")};
        if(!compact)root.Children.Add(Sidebar());
        var work=new Grid{RowDefinitions=new RowDefinitions("Auto,Auto,*,Auto")};if(!compact)Grid.SetColumn(work,1);root.Children.Add(work);
        work.Children.Add(Header());
        var subnav=Subnavigation();Grid.SetRow(subnav,1);work.Children.Add(subnav);
        pageHost=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};Grid.SetRow(pageHost,2);work.Children.Add(pageHost);
        var footer=Ui.Text(notice,"small");footer.Margin=new Thickness(compact?16:40,8);Grid.SetRow(footer,3);work.Children.Add(footer);
        layers=new Grid{Margin=OffScreenMargin};screen=root;layers.Children.Add(root);
        layers.Children.Add(WindowControls());layers.Children.Add(ResizeGrips());Content=layers;RenderPage();ScheduleSave();
    }
    Control Sidebar() {
        var grid=new Grid{RowDefinitions=new RowDefinitions("Auto,*,Auto"),Background=AppTheme.Brush("sidebar")};
        var brand=Ui.Row(Ui.Text("m","brand"),Ui.Text("Media Hub","brand"));brand.Margin=new Thickness(24,24,12,28);grid.Children.Add(brand);
        var links=Ui.Column(8);
        var selected=Registry.Pages.FirstOrDefault(p=>p.Contribution.Id==pageId)?.Contribution.SectionId;
        foreach(var section in Registry.Sections){
            var item=section.Contribution;var b=Ui.Button(item.Title,()=>{query="";var home=Registry.Home(item.Id);if(home!=null)Navigate(home);else Notify("У раздела нет активных функций");},selected==item.Id?"active":"flat");
            b.Content=Ui.IconLabel(item.Icon,item.Title);b.HorizontalAlignment=HorizontalAlignment.Stretch;
            links.Children.Add(b);
        }
        links.Margin=new Thickness(12,0);Grid.SetRow(links,1);grid.Children.Add(links);
        var bottom=Ui.Column(8,Ui.Button("Расширения",()=>HostPage("@extensions"),"flat"),Ui.Button("Настройки",()=>HostPage("@settings"),"flat"));
        bottom.Margin=new Thickness(12,16);Grid.SetRow(bottom,2);grid.Children.Add(bottom);return grid;
    }
    void HostPage(string id){CloseOverlay(false);pageId=id;BuildShell();}
    Control Subnavigation() {
        var selected=Registry.Pages.FirstOrDefault(p=>p.Contribution.Id==pageId);
        var nav=Registry.Navigation.Where(n=>n.Contribution.SectionId==selected?.Contribution.SectionId).ToArray();
        if(compact){
            if(nav.Length==0)return new Border();
            var menu=Ui.Button("В разделе",()=>ShowOverlay("Меню раздела",Ui.Column(8,nav.Select(n=>(Control)Ui.Button(n.Contribution.Title,()=>Navigate(n.Contribution.PageId),n.Contribution.PageId==pageId?"active":"flat")).ToArray())),"flat");
            menu.Margin=new Thickness(16,4,16,0);menu.HorizontalAlignment=HorizontalAlignment.Left;return menu;
        }
        var row=Ui.Row(nav.Select(n=>(Control)Ui.Button(n.Contribution.Title,()=>Navigate(n.Contribution.PageId),n.Contribution.PageId==pageId?"active":"flat")).ToArray());
        row.Margin=new Thickness(compact?16:40,16,16,0);return row;
    }
    string scrollKey="";ScrollViewer? pageScroll;Vector pageOffset;bool scrollRestorePending;
    void CaptureScrollOffset(){if(!scrollRestorePending&&pageScroll!=null)pageOffset=pageScroll.Offset;}
    ScrollViewer CreatePageScroll(){
        var scroll=new ScrollViewer{HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
        scroll.LayoutUpdated+=(_,_)=>{
            if(!scrollRestorePending||!ReferenceEquals(pageHost?.Content,scroll)||!scroll.IsArrangeValid||scroll.Viewport.Height<=0)return;
            scroll.Offset=pageOffset;scrollRestorePending=false;
        };
        return scroll;
    }
    void RenderPage() {
        if(pageHost==null)return;
        DetachPlayerForRender();
        var viewKey=pageId+"|"+System.Text.Json.JsonSerializer.Serialize(arguments.OrderBy(p=>p.Key));
        CaptureScrollOffset();if(scrollKey!=viewKey)pageOffset=default;scrollKey=viewKey;scrollRestorePending=true;
        var focused=FocusManager?.GetFocusedElement() as Control;
        var caret=(focused as TextBox)?.CaretIndex;var selectionStart=(focused as TextBox)?.SelectionStart;var selectionEnd=(focused as TextBox)?.SelectionEnd;
        var focusedName=focused==null?null:Avalonia.Automation.AutomationProperties.GetName(focused);
        Control body;
        try {
            if(pageId=="@extensions")body=ExtensionManager();
            else if(pageId=="@settings")body=Settings();
            else if(pageId=="@style")body=StyleGuide();
            else if(Registry.Pages.FirstOrDefault(p=>p.Contribution.Id==pageId) is {} page)body=renderer.Render(page.Contribution.Build(Context(page.OwnerId)),Context(page.OwnerId));
            else body=Ui.Text("Включите расширение, чтобы открыть его раздел.");
        }catch(Exception e)when(e is not OutOfMemoryException){_ = ReportErrorAsync("ui.page-failed",e);body=Ui.Column(16,Ui.Text("Расширение не смогло открыть страницу","h2"),Ui.Text("Повторите попытку. Событие записано в Диагностику в Настройках.","muted"));}
        // Content replacement temporarily coerces Offset to zero. Retain the requested
        // position through consecutive refreshes, then restore after the new layout.
        if(localPlayer!=null&&!ReferenceEquals(body,localPlayer)){playerRelease=localPlayer.DisposeAsync().AsTask();_ =GuardAsync(()=>playerRelease);}
        if(body is LocalPlayer){pageScroll=null;pageHost.Content=new Border{Child=body,Padding=new Thickness(compact?16:40,12,compact?16:40,16)};return;}
        var scroll=pageScroll=CreatePageScroll();
        scroll.Content=new Border{Child=body,Padding=new Thickness(compact?16:40,24,compact?16:40,32)};
        if(!ReferenceEquals(pageHost.Content,scroll))pageHost.Content=scroll;
        if(!string.IsNullOrEmpty(focusedName))Avalonia.Threading.Dispatcher.UIThread.Post(()=>{var target=Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(pageHost).OfType<Control>().FirstOrDefault(c=>c.IsEnabled&&Avalonia.Automation.AutomationProperties.GetName(c)==focusedName);target?.Focus();if(target is TextBox box&&caret!=null){int size=box.Text?.Length??0;box.CaretIndex=Math.Clamp(caret.Value,0,size);box.SelectionStart=Math.Clamp(selectionStart??0,0,size);box.SelectionEnd=Math.Clamp(selectionEnd??0,0,size);}});
    }
    void Notify(string message){notice=message;BuildShell();}
    sealed class ExtensionContext(ShellWindow shell,string owner) : ILibraryContext,IExternalLinkContext {
        readonly MediaHub.Application.Contracts.IManagedCapabilityScope scope=shell.Registry.Scope(owner);
        readonly IReadOnlyDictionary<string,string> capturedArguments=new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(new Dictionary<string,string>(shell.arguments));
        readonly string capturedSearch=shell.query;
        public string CurrentPage=>shell.pageId;
        public MediaHub.Application.Contracts.IDownloadWorkspace? Downloads {get{Active();return shell.downloads==null?null:new ScopedDownloads(scope,shell.downloads);}}
        public MediaHub.Application.Contracts.IMediaDirectory? MediaDirectory {get{Active();return shell.mediaDirectory==null?null:new ScopedMediaDirectory(scope,shell.mediaDirectory);}}
        public MediaHub.Application.Contracts.IVideoLibrary? Library {get{Active();return shell.videoLibrary==null?null:new ScopedVideoLibrary(scope,shell.videoLibrary);}}
        public ValueTask<MediaHub.Application.Contracts.Result<MediaHub.Application.Contracts.LibraryVideo>> PickCoverAsync(Guid id,string version,CancellationToken ct){Active();if(!scope.Allows(new(MediaHub.Application.Contracts.Right.LibraryWrite,"media"))||!scope.Allows(new(MediaHub.Application.Contracts.Right.FileRead,"import")))throw new UnauthorizedAccessException();return shell.PickLibraryAssetAsync(scope,id,version,false,ct);}
        public ValueTask<MediaHub.Application.Contracts.Result<MediaHub.Application.Contracts.LibraryVideo>> PickRelinkAsync(Guid id,string version,CancellationToken ct){Active();if(!scope.Allows(new(MediaHub.Application.Contracts.Right.LibraryWrite,"media"))||!scope.Allows(new(MediaHub.Application.Contracts.Right.FileRead,"import")))throw new UnauthorizedAccessException();return shell.PickLibraryAssetAsync(scope,id,version,true,ct);}
        public MediaHub.Application.Contracts.ILocalMediaImport? Imports {get{Active();return shell.mediaImports==null?null:new ScopedMediaImport(scope,shell.mediaImports);}}
        public ValueTask<MediaHub.Application.Contracts.Result<MediaHub.Application.Contracts.ImportSource>> PickImportSourceAsync(CancellationToken cancellation){Active();if(!scope.Allows(new(MediaHub.Application.Contracts.Right.FileRead,"import")))throw new UnauthorizedAccessException();return shell.PickImportSourceAsync(scope,cancellation);}
        public ValueTask<MediaHub.Application.Contracts.Result<MediaHub.Application.Contracts.RootInfo>> PickDownloadRootAsync(CancellationToken cancellation){Active();if(!scope.Allows(new(MediaHub.Application.Contracts.Right.DownloadCreate,"local")))throw new UnauthorizedAccessException();return shell.PickDownloadRootAsync(scope,cancellation);}
        public MediaHub.Application.Contracts.IManagedCapabilityScope Scope {get{Active();return scope;}}
        public MediaHub.Application.Contracts.ISourceProvider GetSource(string sourceId){
            Active();throw new UnauthorizedAccessException("No source adapter is registered. Open a saved URL in the system browser.");
        }
        public void OpenExternal(string address){
            Active();if(!scope.Allows(new(MediaHub.Application.Contracts.Right.OpenExternalLink,"web")))throw new UnauthorizedAccessException();
            if(!MediaHub.Application.Contracts.WebAddress.TryNormalize(address,out var normalized))throw new ArgumentException("Only HTTP/HTTPS links are supported");
            var uri=new Uri(normalized);Dispatch(()=>_ = shell.GuardAsync(async()=>{bool launched=await (shell.ExternalUriLaunch?.Invoke(uri)??shell.Launcher.LaunchUriAsync(uri));if(!launched)shell.Notify("Не удалось открыть ссылку браузером системы.");}));
        }
        public void Post(Action update){if(!scope.IsCurrent)return;Avalonia.Threading.Dispatcher.UIThread.Post(()=>{if(!scope.IsCurrent)return;try{update();}catch(InvalidOperationException)when(!scope.IsCurrent){}});}
        void Active(){if(!scope.IsCurrent)throw new InvalidOperationException("Extension generation is no longer active");}
        void Dispatch(Action action){
            Active();
            if(Avalonia.Threading.Dispatcher.UIThread.CheckAccess())action();
            else Avalonia.Threading.Dispatcher.UIThread.Post(()=>{if(scope.IsCurrent)action();});
        }
        public bool Compact=>shell.compact;
        public string Search=>capturedSearch;
        public IReadOnlyDictionary<string,string> Arguments=>capturedArguments;
        public void Navigate(string pageId,IReadOnlyDictionary<string,string>? args=null){var snapshot=args==null?null:new Dictionary<string,string>(args);Dispatch(()=>shell.Navigate(pageId,snapshot));}
        public void Refresh()=>Dispatch(shell.RenderPage);
        public void ShowDialog(string title,ViewNode content)=>Dispatch(()=>shell.ShowOverlay(title,shell.renderer.Render(content,this)));
        public void CloseDialog()=>Dispatch(()=>shell.CloseOverlay());
        public void Notify(string message)=>Dispatch(()=>shell.Notify(message));
    }
}
