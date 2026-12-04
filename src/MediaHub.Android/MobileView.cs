using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Controls.Platform;
using Avalonia.Threading;
using Avalonia.Media;
using Avalonia.VisualTree;
using MediaHub.Application.Contracts;
using MediaHub.Desktop;
using MediaHub.Extensibility;
using MediaHub.Infrastructure;
using MediaHub.Hosting;
using System.Text.Json;
namespace MediaHub.Android;

sealed partial class MobileView : UserControl,IViewHost {
    internal static MobileView? Active {get;private set;}
    readonly Grid layers=new(),shell=new(){RowDefinitions=new("Auto,*,Auto")};
    readonly ContentControl header=new(),pageHost=new();readonly TextBlock summary;
    readonly Border footer;readonly List<Avalonia.Controls.Presenters.ContentPresenter> modalColors=[];
    readonly ViewRenderer renderer;readonly Stack<(string Page,Dictionary<string,string> Args)> history=[];
    MobileRuntime? runtime;DocumentReader? reader;Border? overlay;Grid? modalLayer;IInputElement? returnFocus;
    MobilePlayer? localPlayer;
    Action? dialogCancel;
    Control? workspaceOwner;Func<bool>? workspaceBack;
    IInputPane? inputPane;
    string route="media.documents:home";Dictionary<string,string> arguments=[];bool detached;
    public bool LibraryDetails {get;set;}
    public bool Touch=>true;
    public double BodyWidth=>Math.Max(200,pageHost.Bounds.Width>0?pageHost.Bounds.Width:Bounds.Width);
    public Visual Surface=>this;
    public ExtensionRegistry Registry=>runtime!.Registry;
    sealed record State(string Page,Dictionary<string,string> Arguments,bool Dark);
    internal MobileView(){
        Active=this;renderer=new(this);summary=Ui.Text("Открываем библиотеку…","caption");summary.MaxLines=2;
        shell.Children.Add(header);Grid.SetRow(pageHost,1);shell.Children.Add(pageHost);
        footer=new Border{Child=summary,Padding=new Thickness(12,4),Background=AppTheme.Brush("bg")};Grid.SetRow(footer,2);shell.Children.Add(footer);
        layers.Children.Add(shell);Content=layers;Background=AppTheme.Brush("bg");
        pageHost.Content=Ui.Text("Открываем библиотеку…","status");
        AttachedToVisualTree+=async(_,_)=>{inputPane=TopLevel.GetTopLevel(this)?.InputPane;if(inputPane!=null)inputPane.StateChanged+=InputPaneChanged;UpdateKeyboardBounds();if(runtime==null)await Initialize();};
        DetachedFromVisualTree+=(_,_)=>{if(inputPane!=null)inputPane.StateChanged-=InputPaneChanged;if(runtime!=null)runtime.Peers.Changed-=PeerChanged;inputPane=null;detached=true;if(ReferenceEquals(Active,this))Active=null;_ =Release();};
        SizeChanged+=(_,_)=>UpdateKeyboardBounds();layers.SizeChanged+=(_,_)=>UpdateDialogBounds();
    }
    void InputPaneChanged(object? sender,InputPaneStateEventArgs e)=>UpdateKeyboardBounds(e.NewState==InputPaneState.Open?e.EndRect:default);
    void UpdateKeyboardBounds(Rect? occlusion=null){
        var top=TopLevel.GetTopLevel(this);var rect=occlusion??(inputPane?.State==InputPaneState.Open?inputPane.OccludedRect:default);
        var origin=top==null?default:this.TranslatePoint(default,top)??default;
        // OccludedRect excludes the navigation inset. It need not extend to
        // this view's bottom; intersect client coordinates rather than guessing
        // that the keyboard and safe-area edges coincide.
        double covered=rect.Width>0&&rect.Height>0&&rect.Bottom>origin.Y?Math.Clamp(origin.Y+Bounds.Height-rect.Top,0,Bounds.Height):0;
        layers.Margin=new Thickness(0,0,0,covered);UpdateDialogBounds();
    }
    void UpdateDialogBounds(){if(overlay==null)return;overlay.Width=Math.Max(1,Math.Min(520,layers.Bounds.Width-24));overlay.MaxHeight=Math.Max(1,layers.Bounds.Height-24);}
    async Task Initialize(){
        try{
            runtime=await MobileRuntime.Current;if(detached)return;
            var json=await runtime.Profile.ReadAsync("android","shell");
            if(json!=null)try{var state=JsonSerializer.Deserialize<State>(json);if(state!=null){route=state.Page;arguments=state.Arguments;AppTheme.Apply(state.Dark);}}catch(JsonException){}
            if(!Registry.Pages.Any(p=>p.Contribution.Id==route)){route="media.documents:home";arguments=[];}
            runtime.Peers.Changed+=PeerChanged;Summary("");BuildHeader();Refresh();await ApplyPeerTheme();
        }catch(Exception e)when(e is not OutOfMemoryException){
#if DEBUG
            File.WriteAllText(Path.Combine(global::Android.App.Application.Context.FilesDir!.AbsolutePath,"android-startup-error.txt"),e.ToString());
#endif
            summary.Text="Библиотека недоступна.";pageHost.Content=new Border{Child=Ui.Column(16,Ui.Text("Не удалось открыть библиотеку","section"),Ui.Text("Данные сохранены. Закройте приложение и повторите запуск. Код: "+e.GetType().Name,"error")),Padding=new Thickness(16)};}
    }
    void BuildHeader(string? caption=null){
        var title=Ui.Text(caption??Registry.Pages.FirstOrDefault(p=>p.Contribution.Id==route)?.Contribution.Title??"Media Hub","section");title.VerticalAlignment=VerticalAlignment.Center;title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;
        header.Content=new Border{Child=Ui.Grid("Auto,*,Auto",NavigationControl(),title,Ui.IconButton("Сменить тему","sun",ToggleTheme)),Background=AppTheme.Brush("bg"),BorderBrush=AppTheme.Brush("divider"),BorderThickness=new Thickness(0,0,0,1)};
        Background=AppTheme.Brush("bg");
        footer.Background=AppTheme.Brush("bg");summary.Foreground=AppTheme.Brush("muted");
    }
    int themeWrites;
    void PeerChanged()=>Dispatcher.UIThread.Post(()=>_ =ApplyPeerTheme());
    async Task ApplyPeerTheme(){
        try{if(runtime==null||detached||themeWrites>0||overlay!=null)return;var theme=await runtime.Peers.ThemeAsync();if(theme is not ("dark" or "light")||themeWrites>0||overlay!=null||detached||AppTheme.Dark==(theme=="dark"))return;AppTheme.Apply(theme=="dark");BuildHeader();Refresh();await SaveAsync(suspend:false);}
        catch(Exception e)when(e is not OutOfMemoryException){if(runtime!=null)await runtime.Profile.RecordAsync("android.peer-theme.failed",e);}
    }
    void ToggleTheme(){CloseDialog();AppTheme.Apply(!AppTheme.Dark);BuildHeader();Refresh();_ =SaveAsync(suspend:false);if(runtime!=null){themeWrites++;_ =PublishTheme(AppTheme.Dark);}}
    async Task PublishTheme(bool dark){try{await runtime!.Peers.PublishThemeAsync(dark);}catch(Exception e)when(e is not OutOfMemoryException){await runtime!.Profile.RecordAsync("android.theme-save.failed",e);Notice("Не удалось сохранить оформление для синхронизации. Повторите выбор темы.");}finally{themeWrites--;}}
    public Control NavigationControl()=>Ui.IconButton("Разделы приложения","menu",ShowNavigation);
    public void WorkspaceBack(Control owner,Func<bool>? handler){if(handler!=null){workspaceOwner=owner;workspaceBack=handler;}else if(ReferenceEquals(workspaceOwner,owner)){workspaceOwner=null;workspaceBack=null;}}
    void ShowNavigation(){
        var items=Ui.Column(4);
        foreach(var section in Registry.Sections){
            if(route.StartsWith("media.video:",StringComparison.Ordinal)&&section.Contribution.Id=="media.video:section"&&section.Contribution.Sidebar!=null){items.Children.Add(renderer.Render(section.Contribution.Sidebar(Context(section.OwnerId)),Context(section.OwnerId),Math.Max(200,Bounds.Width-68)));continue;}
            var captured=section.Contribution.Id;var button=Ui.Button(section.Contribution.Title,()=>Navigate(Registry.Home(captured)!),"flat");button.Content=Ui.IconLabel(section.Contribution.Icon,section.Contribution.Title);button.HorizontalAlignment=HorizontalAlignment.Stretch;items.Children.Add(button);
        }
        var theme=Ui.Button("Сменить тему",ToggleTheme,"flat");theme.Content=Ui.IconLabel("sun","Сменить тему");theme.HorizontalAlignment=HorizontalAlignment.Stretch;items.Children.Add(theme);ShowDialog("Разделы",items);
    }
    public IExtensionContext Context(string owner)=>new ContextBridge(this,owner);
    public void Guard(Action action){try{action();}catch(Exception e)when(e is not OutOfMemoryException){Notice("Действие не выполнено. Повторите попытку. Код: "+e.GetType().Name);if(runtime!=null)_ =runtime.Profile.RecordAsync("android.ui.failed",e);}}
    public void Summary(string value){summary.Text=value;footer.IsVisible=value.Length>0;}
    void Notice(string text)=>Summary(text);
    void Navigate(string page, IReadOnlyDictionary<string,string>? args=null){
        if(!Registry.Pages.Any(p=>p.Contribution.Id==page)){Notice("Модуль недоступен.");return;}
        CloseDialog();Summary("");if(route!=page)history.Push((route,new(arguments)));route=page;arguments=args==null?[]:new(args);BuildHeader();Refresh();_ =SaveAsync(suspend:false);
    }
    void Refresh(){
        if(detached||runtime==null)return;
        var page=Registry.Pages.FirstOrDefault(p=>p.Contribution.Id==route);if(page==null)return;
        if(localPlayer is {Current:true}&&route is "media.video:playback.player" or "media.devices:player"&&Guid.TryParse(arguments.GetValueOrDefault("id"),out var currentId)&&localPlayer.Id==currentId)return;
        Summary("");
        if(reader?.Parent is ContentControl parent)parent.Content=null;
        var context=Context(page.OwnerId);Control content;
        try{
            var node=page.Contribution.Build(context);
            if(node.Kind==ViewKind.Column&&node.Children.FirstOrDefault() is {Kind:ViewKind.Text,Role:"h1" or "page"} heading){BuildHeader(heading.Text);node=node with{Children=node.Children.Skip(1).ToArray()};}
            content=renderer.Render(node,context);
        }catch(Exception e)when(e is not OutOfMemoryException){content=Ui.Text("Не удалось открыть раздел. Код: "+e.GetType().Name,"error");}
        if(reader!=null&&!ReferenceEquals(content,reader)){_ =reader.DisposeAsync();reader=null;}
        if(localPlayer!=null&&!ReferenceEquals(content,localPlayer)){_ =localPlayer.DisposeAsync();localPlayer=null;}
        pageHost.Content=content is DocumentReader or MobilePlayer||content.Name=="Workspace"?content:Ui.Scroll(new Border{Child=content,Padding=new Thickness(16)});
        header.IsVisible=content is not (DocumentReader or MobilePlayer)&&content.Name!="Workspace";
    }
    public Control Player(ViewNode node,IExtensionContext context){
        Summary("");if(context is not IScopedExtensionContext bridge||!Guid.TryParse(node.Value,out var id))return Ui.Text("Выберите доступное видео.","status");
        PeerPlaybackSource? remote=null;
        if(context.Arguments.TryGetValue("peer",out var peerRaw)){
            if(!bridge.Scope.Allows(new(Right.Playback,"peer"))||!bridge.Scope.Allows(new(Right.PeerControl,"lan"))||runtime!.Peers.Node==null||!Guid.TryParse(peerRaw,out var peer)||!context.Arguments.TryGetValue("asset",out var assetRaw)||assetRaw.Length>8192)return Ui.Text("Нет разрешения на просмотр с устройства.","error");
            var asset=JsonSerializer.Deserialize<DeviceFile>(assetRaw);if(asset==null||asset.Document!=Guid.Empty)return Ui.Text("Выберите доступное видео.","error");remote=new(runtime.Peers.Node,peer,new(asset.Root,asset.Sha256,asset.Bytes,asset.Name,asset.Format));
        }else if(!bridge.Scope.Allows(new(Right.Playback,"media")))return Ui.Text("Нет разрешения на просмотр видео.","error");
        if(localPlayer==null||!localPlayer.Current||localPlayer.Id!=id||localPlayer.RemotePeer!=remote?.Peer){
            if(localPlayer!=null)_ =localPlayer.DisposeAsync();bool autoplay=arguments.Remove("autoplay",out var flag)&&flag=="true";var source=remote;
            localPlayer=new(id,runtime!,bridge.Scope,()=>Navigate(source==null?"media.video:library.home":"media.devices:device",source==null?null:new Dictionary<string,string>{{"peer",source.Peer.ToString()}}),next=>Navigate("media.video:playback.player",new Dictionary<string,string>{{"id",next.ToString()},{"local","true"},{"autoplay","true"}}),ShowDialog,CloseDialog,autoplay,source);ScopedPlaybackOwner.Register(bridge.Scope,localPlayer);
        }return localPlayer;
    }
    public Control Reader(ViewNode node,IExtensionContext context){
        Summary("");
        if(context is not IDocumentContext bridge||bridge.Documents is not {} documents||!Guid.TryParse(node.Value,out var id))return Ui.Text("Выберите документ.","status");
        if(reader==null||!reader.Current||reader.Id!=id){if(reader!=null)_ =reader.DisposeAsync();reader=new(id,documents,bridge.Scope,()=>Navigate("media.documents:home"),ShowDialog,CloseDialog,address=>OpenExternal(bridge.Scope,address),(revision,ct)=>Export(documents,id,revision,ct),touch:true,toggleTheme:ToggleTheme);bridge.Scope.Own(reader);}
        reader.UpdateTheme();return reader;
    }
    internal bool DismissPopup(){
        // Android overlay popups are not always in TopLevel.OpenedPopups.
        // Consume Back at the owning selector before navigating the page.
        var selector=this.GetVisualDescendants().OfType<ComboBox>().LastOrDefault(x=>x.IsDropDownOpen);
        if(selector!=null){selector.IsDropDownOpen=false;return true;}
        // Close the deepest platform popup before dialogs, panels or routes.
        var popup=TopLevel.GetTopLevel(this)?.OpenedPopups.LastOrDefault();
        if(popup!=null){while(popup.OpenedPopups.LastOrDefault() is {} nested)popup=nested;popup.IsOpen=false;return true;}
        return false;
    }
    internal bool Back(){
        if(DismissPopup())return true;
        if(overlay!=null){CancelDialog();return true;}if(reader?.BackPanel()==true||localPlayer?.Back()==true||workspaceBack?.Invoke()==true)return true;
        if(history.TryPop(out var previous)){route=previous.Page;arguments=previous.Args;BuildHeader();Refresh();_ =SaveAsync(suspend:false);return true;}
        if(route!="media.documents:home"){Navigate("media.documents:home");return true;}return false;
    }
    internal async Task SaveAsync(bool suspend=true){
        try{if(suspend&&reader!=null)await reader.SuspendAsync();if(suspend&&localPlayer!=null)await localPlayer.SuspendAsync();if(runtime!=null)await runtime.Profile.WriteAsync("android","shell",JsonSerializer.Serialize(new State(route,new(arguments),AppTheme.Dark)));}
        catch(Exception e)when(e is not OutOfMemoryException){if(runtime!=null)try{await runtime.Profile.RecordAsync("android.save.failed",e);}catch(Exception){} }
    }
    async Task Release(){await SaveAsync();if(reader!=null){await reader.DisposeAsync();reader=null;}if(localPlayer!=null){await localPlayer.DisposeAsync();localPlayer=null;}}
    void ShowDialog(string title,Control content)=>ShowDialog(title,content,null);
    void ShowDialog(string title,Control content,Action? cancelAction){
        CloseDialog();dialogCancel=cancelAction;localPlayer?.Obscure(true);returnFocus=TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();var cancel=Ui.Button("Отмена",CancelDialog,"primary");var heading=Ui.Text(title,"section");heading.VerticalAlignment=VerticalAlignment.Center;
        var pane=new Grid{RowDefinitions=new("Auto,*")};pane.Children.Add(Ui.Grid("*,Auto",heading,cancel));var scroll=Ui.Scroll(content);scroll.Margin=new Thickness(0,16,0,0);Grid.SetRow(scroll,1);pane.Children.Add(scroll);
        KeyboardNavigation.SetTabNavigation(pane,KeyboardNavigationMode.Cycle);
        overlay=new Border{Child=pane,Padding=new Thickness(16),Background=AppTheme.Brush("surface"),BorderBrush=AppTheme.Brush("divider"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(4),Margin=new Thickness(12),HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};UpdateDialogBounds();
        modalLayer=new Grid{Background=new SolidColorBrush(Color.Parse("#80000000"))};modalLayer.Children.Add(overlay);
        foreach(var button in shell.GetVisualDescendants().OfType<Button>())if(button.GetVisualDescendants().OfType<Avalonia.Controls.Presenters.ContentPresenter>().FirstOrDefault(p=>p.Name=="PART_ContentPresenter") is {} presenter){presenter.Opacity=1;presenter.Background=button.Background;presenter.Foreground=button.Foreground;presenter.BorderBrush=button.BorderBrush;modalColors.Add(presenter);}
        layers.Children.Add(modalLayer);shell.Classes.Add("modal-background");shell.IsEnabled=false;Dispatcher.UIThread.Post(()=>cancel.Focus(),DispatcherPriority.Loaded);
    }
    void CancelDialog(){var cancel=dialogCancel;CloseDialog();if(cancel!=null)Guard(cancel);}
    void CloseDialog(){if(overlay==null)return;dialogCancel=null;foreach(var p in modalColors){p.ClearValue(Visual.OpacityProperty);p.ClearValue(Avalonia.Controls.Presenters.ContentPresenter.BackgroundProperty);p.ClearValue(Avalonia.Controls.Presenters.ContentPresenter.ForegroundProperty);p.ClearValue(Avalonia.Controls.Presenters.ContentPresenter.BorderBrushProperty);}modalColors.Clear();layers.Children.Remove(modalLayer!);modalLayer=null;overlay=null;shell.IsEnabled=true;shell.Classes.Remove("modal-background");localPlayer?.Obscure(false);returnFocus?.Focus();returnFocus=null;}
    async ValueTask<Result<DocumentCandidate>> PickDocument(IManagedCapabilityScope scope,CancellationToken ct){
        if(!Dispatcher.UIThread.CheckAccess())return await Dispatcher.UIThread.InvokeAsync(()=>PickDocument(scope,ct).AsTask());
        if(!scope.Allows(new(Right.FileRead,"documents"))||!scope.Allows(new(Right.DocumentWrite,"documents")))return Result<DocumentCandidate>.Fail("permission-denied","Нет доступа к импорту документов.");
        try{
            var storage=TopLevel.GetTopLevel(this)!.StorageProvider;
            // Some Android providers expose FB2 as application/octet-stream.
            // Content/extension/quotas are validated by StageImport, never by MIME alone.
            var files=await storage.OpenFilePickerAsync(new(){Title="Добавить документ",AllowMultiple=false,FileTypeFilter=[new("Документы"){Patterns=["*.pdf","*.epub","*.fb2"],MimeTypes=["application/pdf","application/epub+zip","application/x-fictionbook+xml","text/xml","application/xml","application/octet-stream"]}]});
            if(files.Count==0)return Result<DocumentCandidate>.Fail("cancelled","Выбор отменён.");
            using var file=files[0];await using var stream=await file.OpenReadAsync();ct.ThrowIfCancellationRequested();
            return await runtime!.Documents.StageImportAsync(file.Name,stream,ct);
        }catch(OperationCanceledException){return Result<DocumentCandidate>.Fail("cancelled","Выбор отменён.");}
        catch(Exception e)when(e is not OutOfMemoryException){return Result<DocumentCandidate>.Fail("file-unavailable","Не удалось прочитать файл. Выберите доступный PDF, EPUB или FB2.",true);}
    }
    async Task<Result<bool>> Export(IDocumentWorkspace workspace,Guid id,Guid revision,CancellationToken ct){
        var info=await workspace.GetAsync(id,ct);if(!info.Success)return new(default,info.Error);
        var file=await TopLevel.GetTopLevel(this)!.StorageProvider.SaveFilePickerAsync(new(){Title="Экспортировать документ",SuggestedFileName="document."+info.Value!.Format});
        if(file==null)return Result<bool>.Fail("cancelled","Экспорт отменён.");
        using(file){await using var stream=await file.OpenWriteAsync();return await workspace.ExportAsync(id,revision,stream,ct);}
    }
    void OpenExternal(IManagedCapabilityScope scope,string address){
        if(!scope.Allows(new(Right.OpenExternalLink,"web"))||!WebAddress.TryNormalize(address,out var normalized))throw new UnauthorizedAccessException();
        _=TopLevel.GetTopLevel(this)!.Launcher.LaunchUriAsync(new Uri(normalized));
    }
    sealed class ContextBridge : IDocumentContext,IExternalLinkContext,IPlaybackLibraryContext,IPeerContext {
        readonly MobileView view;readonly IManagedCapabilityScope scope;readonly IReadOnlyDictionary<string,string> args;
        internal ContextBridge(MobileView view,string owner){this.view=view;scope=view.Registry.Scope(owner);args=new Dictionary<string,string>(view.arguments);}
        public IManagedCapabilityScope Scope=>scope;
        public IPeerWorkspace Peers=>new ScopedPeers(scope,view.runtime!.Peers);
        public void PlayRemote(Guid peer,DeviceFile file){if(!scope.Allows(new(Right.PeerControl,"lan"))||!scope.Allows(new(Right.Playback,"peer")))throw new UnauthorizedAccessException();Navigate("media.devices:player",new Dictionary<string,string>{{"id",new Guid(Convert.FromHexString(file.Sha256).AsSpan(0,16)).ToString()},{"peer",peer.ToString()},{"asset",JsonSerializer.Serialize(file)}});}
        public bool Compact=>true;public string Search=>"";public IReadOnlyDictionary<string,string> Arguments=>args;
        public IDocumentWorkspace Documents=>new ScopedDocuments(scope,view.runtime!.Documents);
        public string CurrentPage=>view.route;
        public IDownloadWorkspace Downloads=>new AndroidDownloads(scope,view.runtime!.Downloads);
        public IMediaDirectory MediaDirectory=>new ScopedMediaDirectory(scope,view.runtime!.Media);
        public ILocalMediaImport Imports=>new ScopedMediaImport(scope,view.runtime!.MobileImports);
        public IVideoLibrary Library=>new ScopedVideoLibrary(scope,view.runtime!.Library);
        public async ValueTask<Result<RootInfo>> PickDownloadRootAsync(CancellationToken ct){if(!scope.Allows(new(Right.DownloadCreate,"local")))return Result<RootInfo>.Fail("permission-denied","Нет доступа к загрузкам.");return await view.runtime!.Media.DownloadTargetAsync(null,ct);}
        public ValueTask<Result<ImportSource>> PickImportSourceAsync(CancellationToken ct)=>view.PickVideo(scope,ct);
        public ValueTask<Result<LibraryVideo>> PickCoverAsync(Guid video,string version,CancellationToken ct)=>view.PickVideoAsset(scope,video,version,false,ct);
        public ValueTask<Result<LibraryVideo>> PickRelinkAsync(Guid video,string version,CancellationToken ct)=>view.PickVideoAsset(scope,video,version,true,ct);
        public ValueTask<Result<bool>> SetWatchStateAsync(Guid id,string version,bool watched,bool reset,CancellationToken ct)=>scope.Allows(new(Right.LibraryWrite,"media"))?view.runtime!.Library.SetWatchStateAsync(id,version,watched,reset,ct):ValueTask.FromResult(Result<bool>.Fail("permission-denied","Нет доступа к видеотеке."));
        public ValueTask<Result<DocumentCandidate>> PickDocumentAsync(CancellationToken ct)=>view.PickDocument(scope,ct);
        public ISourceProvider GetSource(string id)=>throw new UnauthorizedAccessException("No source adapter registered");
        void Dispatch(Action action){if(!scope.IsCurrent)return;if(Dispatcher.UIThread.CheckAccess())view.Guard(action);else Dispatcher.UIThread.Post(()=>{if(scope.IsCurrent)view.Guard(action);});}
        public void Post(Action update)=>Dispatch(update);
        public void Navigate(string page,IReadOnlyDictionary<string,string>? arguments=null)=>Dispatch(()=>view.Navigate(page,arguments));
        public void Refresh()=>Dispatch(view.Refresh);
        public void ShowDialog(string title,ViewNode content)=>Dispatch(()=>{
            Action? cancel=null;
            ViewNode Clean(ViewNode node){
                var children=new List<ViewNode>();foreach(var child in node.Children){if(child.Kind==ViewKind.Button&&child.Text=="Отмена"){cancel??=child.Click;continue;}children.Add(Clean(child));}
                return node with{Children=children};
            }
            var body=Clean(content);view.ShowDialog(title,view.renderer.Render(body,this,Math.Max(200,Math.Min(480,view.Bounds.Width-56))),cancel);
        });
        public void CloseDialog()=>Dispatch(view.CloseDialog);
        public void Notify(string message)=>Dispatch(()=>view.Notice(message));
        public void OpenExternal(string address)=>Dispatch(()=>view.OpenExternal(scope,address));
    }
}
