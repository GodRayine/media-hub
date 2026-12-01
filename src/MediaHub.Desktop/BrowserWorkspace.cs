using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
namespace MediaHub.Desktop;

// A bounded browser workspace, not a document inside the app's ScrollViewer.
// Hidden tabs retain their native view/history; browser pages never expose a script bridge.
internal sealed class BrowserWorkspace : Grid,IDisposable {
    sealed class Tab {
        public string Url="";public bool Ready,Loading,ResumeRequired;public NativeWebView? Web;public WindowsBrowserPolicy? Policy;
        public Grid Host=new();public string Title=>Url.Length==0?"Новая вкладка":new Uri(Url).Host;
    }
    readonly ISourceExtensionContext context;readonly IManagedCapabilityScope scope;readonly string profile;readonly bool native;
    readonly Action<string> download;readonly Action sites,downloads;readonly Action<Exception> failure;
    readonly List<Tab> tabs=[];readonly StackPanel tabItems=new(){Orientation=Orientation.Horizontal};
    readonly Grid deck=new(),toolbar=new(){ColumnDefinitions=new("44,44,44,*,44")};
    readonly TextBox location=new(){MinWidth=0};readonly Border tabBar=new(),addressBox=new(),loadingLine=new(){Height=2};
    readonly Border errorBox=new(){Padding=new Thickness(12,6),IsVisible=false};
    readonly TextBlock error;readonly Button back,forward,reload,add;readonly Dictionary<Button,string> icons=[];
    Tab active=null!;string? lastRequest;bool disposed;int moving;
    internal bool IsCurrent=>!disposed&&scope.IsCurrent;
    internal int TabCount=>tabs.Count;
    internal string CurrentAddress=>active.Url;
    internal Control Viewport=>deck;
    internal BrowserWorkspace(ISourceExtensionContext context,string profile,bool native,Action<string> download,Action sites,Action downloads,Action<Exception> failure){
        this.context=context;scope=context.Scope;this.profile=profile;this.native=native;this.download=download;this.sites=sites;this.downloads=downloads;this.failure=failure;
        RowDefinitions=new("Auto,Auto,Auto,*");AutomationProperties.SetName(this,"Рабочая область браузера");
        var strip=new Grid{Margin=new Thickness(8,0)};
        strip.Children.Add(new ScrollViewer{Content=tabItems,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Disabled});
        add=Icon("Новая вкладка","plus",()=>NewTab());tabBar.Child=strip;Children.Add(tabBar);
        back=Icon("Назад по страницам","chevron-left",()=>History(false));forward=Icon("Вперёд по страницам","chevron-right",()=>History(true));reload=Icon("Обновить страницу","refresh",Reload);
        toolbar.Margin=new Thickness(8,6);toolbar.Children.Add(back);Grid.SetColumn(forward,1);toolbar.Children.Add(forward);Grid.SetColumn(reload,2);toolbar.Children.Add(reload);
        location.PlaceholderText="Введите адрес сайта";location.BorderThickness=new Thickness(0);location.Background=Brushes.Transparent;location.Padding=new Thickness(4,8);AutomationProperties.SetName(location,"Адрес страницы");
        location.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;NavigateInput();}};
        var address=new Grid{ColumnDefinitions=new("28,*,36")};var world=Ui.Icon("world");world.Width=16;world.Height=16;world.Margin=new Thickness(6,0,0,0);world.Tag="address-symbol";address.Children.Add(world);
        Grid.SetColumn(location,1);address.Children.Add(location);var go=Icon("Перейти по адресу","arrow-up-right",NavigateInput);go.Width=36;Grid.SetColumn(go,2);address.Children.Add(go);
        addressBox.Child=address;addressBox.CornerRadius=new CornerRadius(8);addressBox.BorderThickness=new Thickness(1);addressBox.Margin=new Thickness(4,0);Grid.SetColumn(addressBox,3);toolbar.Children.Add(addressBox);
        var menu=Icon("Меню браузера","dots",Menu);Grid.SetColumn(menu,4);toolbar.Children.Add(menu);Grid.SetRow(toolbar,1);Children.Add(toolbar);
        var notices=new StackPanel();notices.Children.Add(loadingLine);error=Ui.Text("","error");errorBox.Child=error;notices.Children.Add(errorBox);Grid.SetRow(notices,2);Children.Add(notices);
        Grid.SetRow(deck,3);Children.Add(deck);
        SizeChanged+=(_,_)=>{bool narrow=Bounds.Width<480;forward.IsVisible=!narrow;toolbar.ColumnDefinitions[1].Width=narrow?new GridLength(0):new GridLength(44);};
        NewTab(false);ApplyTheme();
    }
    Button Icon(string label,string icon,Action action){var button=Ui.Button(label,action,"flat");button.Width=44;button.Height=44;button.Padding=new Thickness(0);icons[button]=icon;button.Classes.Add("browser-icon");var image=Ui.Icon(icon);image.Width=16;image.Height=16;button.Content=image;return button;}
    internal void ApplyTheme(){
        Background=AppTheme.Brush("bg");tabBar.Background=AppTheme.Brush("sidebar");addressBox.Background=AppTheme.Brush("surface");addressBox.BorderBrush=AppTheme.Brush("divider");loadingLine.Background=AppTheme.Brush("accent");errorBox.Background=AppTheme.Brush("surface");error.Foreground=AppTheme.Brush("danger");
        location.FontFamily=Typography.Family("input");location.FontSize=Typography.Size("input");location.Foreground=AppTheme.Brush("ink");
        foreach(var (button,icon) in icons){var image=Ui.Icon(icon);image.Width=16;image.Height=16;button.Content=image;}
        if(addressBox.Child is Grid address){var old=address.Children.First(c=>Equals(c.Tag,"address-symbol"));int index=address.Children.IndexOf(old);var symbol=Ui.Icon("world");symbol.Width=16;symbol.Height=16;symbol.Margin=new Thickness(6,0,0,0);symbol.Tag="address-symbol";address.Children[index]=symbol;}
        foreach(var tab in tabs){tab.Host.Background=AppTheme.Brush("bg");if(tab.Web==null)Empty(tab);}Tabs();Update();
    }
    internal void OpenRequested(string url,bool allow){
        if(lastRequest!=url){lastRequest=url;if(url.Length>0){var existing=tabs.FirstOrDefault(t=>t.Url==url);if(existing!=null)Select(existing);else if(active.Url.Length==0)Open(active,url,allow);else{NewTab(false);Open(active,url,allow);}}}
        if(active.ResumeRequired&&allow)Open(active,active.Url,true);ApplyTheme();
    }
    internal void NewTab(bool focus=true){
        if(tabs.Count>=12){Error("Открыто 12 вкладок. Закройте ненужную вкладку, чтобы добавить новую.");return;}
        var tab=new Tab();tabs.Add(tab);deck.Children.Add(tab.Host);Empty(tab);Select(tab);if(focus)FocusAddress();
    }
    void Empty(Tab tab){
        tab.Host.Children.Clear();string caption=tab.ResumeRequired?"Вкладка сохранена":"Новая вкладка";
        Control content;
        if(!native&&tab.Url.Length>0)content=Ui.Text("Встроенный браузер · "+tab.Url,"muted");
        else content=Ui.Column(12,Ui.Text(caption,"h2"),Ui.Text(tab.ResumeRequired?"Откройте страницу, когда будете готовы.":"Введите адрес в строке сверху или выберите сохранённый сайт.","muted"),tab.ResumeRequired?Ui.Button("Восстановить вкладку",()=>Open(tab,tab.Url,true)):Ui.Button("Мои сайты",sites,"flat"));
        content.HorizontalAlignment=HorizontalAlignment.Center;content.VerticalAlignment=VerticalAlignment.Center;content.MaxWidth=440;content.Margin=new Thickness(24);tab.Host.Children.Add(content);
    }
    void Tabs(){
        tabItems.Children.Clear();
        foreach(var tab in tabs){
            var title=Ui.Text(tab.Title,"control");title.ClearValue(TextBlock.ForegroundProperty);title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;title.VerticalAlignment=VerticalAlignment.Center;
            var select=Ui.Button("Вкладка: "+tab.Title,()=>Select(tab),"flat");select.Content=title;select.Padding=new Thickness(12,8);select.HorizontalContentAlignment=HorizontalAlignment.Left;
            var close=Ui.Button("Закрыть вкладку: "+tab.Title,()=>Close(tab),"flat");var closeIcon=Ui.Icon("x");closeIcon.Width=16;closeIcon.Height=16;close.Content=closeIcon;close.Padding=new Thickness(0);close.Width=44;close.Height=44;
            var card=new Grid{ColumnDefinitions=new("*,44"),Width=220,MinHeight=44};card.Children.Add(select);Grid.SetColumn(close,1);card.Children.Add(close);tabItems.Children.Add(new Border{Child=card,CornerRadius=new CornerRadius(8,8,0,0),Background=AppTheme.Brush(tab==active?"bg":"sidebar")});
        }
        tabItems.Children.Add(add);
    }
    void Select(Tab tab){active=tab;foreach(var t in tabs)t.Host.IsVisible=t==active;location.Text=tab.Url;Error("");Tabs();Update();}
    void Close(Tab tab){bool selected=tab==active;int index=tabs.IndexOf(tab);if(index<0)return;deck.Children.Remove(tab.Host);tab.Host.Children.Clear();if(OperatingSystem.IsWindows())tab.Policy?.Dispose();tab.Policy=null;tabs.Remove(tab);if(tabs.Count==0)NewTab();else if(selected)Select(tabs[Math.Min(index,tabs.Count-1)]);else{Tabs();Update();}}
    void Update(){back.IsEnabled=active.Ready&&active.Web?.CanGoBack==true;forward.IsEnabled=active.Ready&&active.Web?.CanGoForward==true;loadingLine.Opacity=active.Loading?1:0;icons[reload]=active.Loading?"x":"refresh";var image=Ui.Icon(icons[reload]);image.Width=16;image.Height=16;reload.Content=image;var label=active.Loading?"Остановить страницу":"Обновить страницу";AutomationProperties.SetName(reload,label);ToolTip.SetTip(reload,label);}
    void Error(string value){error.Text=value;errorBox.IsVisible=value.Length>0;}
    internal void FocusAddress(){location.Focus();location.SelectAll();}
    void NavigateInput(){var value=location.Text??"";if(value.StartsWith("magnet:",StringComparison.OrdinalIgnoreCase)){Handoff(value);return;}if(!WebAddress.TryNormalize(value,out var url)){Error("Введите HTTP- или HTTPS-адрес сайта.");return;}Open(active,url,true);}
    static bool Allowed(Uri? uri)=>uri!=null&&uri.Scheme is "http" or "https"&&uri.UserInfo.Length==0;
    static bool Candidate(Uri uri)=>uri.Scheme=="magnet"||uri.AbsolutePath.EndsWith(".torrent",StringComparison.OrdinalIgnoreCase);
    void Handoff(string value){
        if(value.StartsWith("blob:",StringComparison.Ordinal)){Error("Временная ссылка сайта недоступна загрузчику. Используйте исходную HTTPS-ссылку или magnet.");return;}
        if(Uri.TryCreate(value,UriKind.Absolute,out var uri)&&uri.Scheme is "https" or "magnet"&&uri.UserInfo.Length==0)context.Post(()=>download(value));else Error("Для загрузки нужна HTTPS-ссылка или magnet.");
    }
    void Open(Tab tab,string url,bool allow){
        if(Uri.TryCreate(url,UriKind.Absolute,out var candidate)&&Candidate(candidate)){Handoff(url);return;}
        tab.Url=url;tab.ResumeRequired=!allow;Select(tab);
        if(!native||!allow){Empty(tab);return;}
        if(tab.Web==null)CreateWeb(tab);else if(tab.Ready)tab.Web.Source=new Uri(url);
        tab.Web?.Focus();
    }
    void CreateWeb(Tab tab){
        var web=new NativeWebView{AdapterPreference=[WebViewAdapterType.WebView2]};tab.Web=web;tab.Host.Children.Clear();tab.Host.Children.Add(web);
        web.EnvironmentRequested+=(_,e)=>{if(e is WindowsWebView2EnvironmentRequestedEventArgs env){env.UserDataFolder=Path.Combine(profile,"browser","web");env.ProfileName="MediaHub";env.AllowSingleSignOnUsingOSPrimaryAccount=false;env.ExperimentalOffscreen=false;}};
        web.NavigationStarted+=(_,e)=>{if(e.Request?.AbsoluteUri=="about:blank")return;if(e.Request is {} uri&&Candidate(uri)){e.Cancel=true;Handoff(uri.AbsoluteUri);}else if(!Allowed(e.Request)){e.Cancel=true;Error("Этот тип ссылки не открывается в браузере.");}else{tab.Loading=true;if(tab==active){Error("");Update();}}};
        web.NewWindowRequested+=(_,e)=>{e.Handled=true;if(e.Request is {} uri&&Candidate(uri))Handoff(uri.AbsoluteUri);else if(Allowed(e.Request)){if(tabs.Count<12){NewTab(false);Open(active,e.Request!.AbsoluteUri,true);}else Error("Открыто 12 вкладок. Закройте ненужную вкладку, чтобы добавить новую.");}};
        web.AdapterCreated+=(_,e)=>{try{
            if(e.TryGetPlatformHandle() is not IWindowsWebView2PlatformHandle handle)throw new NotSupportedException();if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException();
            tab.Policy=new(handle.CoreWebView2,Handoff,handle.CoreWebView2Controller,QueueNativeKey);tab.Ready=true;if(tab.Url.Length>0)web.Source=new Uri(tab.Url);
        }catch(Exception exception)when(exception is not OutOfMemoryException){tab.Host.Children.Clear();tab.Web=null;tab.Ready=false;Error("Не удалось запустить браузер. Проверьте WebView2 и повторите открытие вкладки.");failure(exception);}};
        web.AdapterDestroyed+=(_,_)=>{tab.Ready=false;if(OperatingSystem.IsWindows())tab.Policy?.Dispose();tab.Policy=null;};
        web.NavigationCompleted+=(_,e)=>{tab.Loading=false;if(Allowed(web.Source))tab.Url=web.Source.AbsoluteUri;if(tab==active){if(!location.IsFocused)location.Text=tab.Url;Update();if(!e.IsSuccess)Error("Не удалось открыть страницу. Проверьте сеть и обновите её.");}Tabs();};
        web.ProcessTerminated+=(_,_)=>{tab.Ready=false;tab.Loading=false;web.IsVisible=false;if(tab==active){Update();Error("Процесс вкладки завершился. Закройте её и откройте сайт заново.");}};
    }
    void History(bool forward){if(active.Web is not {} web||!active.Ready)return;if(forward&&web.CanGoForward)web.GoForward();else if(!forward&&web.CanGoBack)web.GoBack();}
    void Reload(){if(active.Loading){active.Web?.Stop();active.Loading=false;Update();}else if(active.Ready)active.Web?.Refresh();else if(active.Url.Length>0)Open(active,active.Url,true);}
    void Menu(){context.ShowDialog("Браузер",V.Column(V.Button("Мои сайты",()=>{context.CloseDialog();sites();}),V.Button("Загрузки",()=>{context.CloseDialog();downloads();}),V.Button("Новая вкладка",()=>{context.CloseDialog();NewTab();}),V.Button("Закрыть текущую вкладку",()=>{context.CloseDialog();Close(active);})));}
    bool QueueNativeKey(int code,int modifiers){
        bool ctrl=(modifiers&1)!=0,alt=(modifiers&4)!=0;
        if(!(ctrl&&code is 76 or 75 or 84 or 87 or 9 or 82||code==116||alt&&code is 37 or 39||code==27&&active.Loading))return false;
        var key=code switch{76=>Key.L,75=>Key.K,84=>Key.T,87=>Key.W,9=>Key.Tab,82=>Key.R,116=>Key.F5,37=>Key.Left,39=>Key.Right,_=>Key.Escape};
        var flags=(ctrl?KeyModifiers.Control:KeyModifiers.None)|((modifiers&2)!=0?KeyModifiers.Shift:KeyModifiers.None)|(alt?KeyModifiers.Alt:KeyModifiers.None);
        Avalonia.Threading.Dispatcher.UIThread.Post(()=>{if(IsCurrent)HandleKey(new KeyEventArgs{Key=key,KeyModifiers=flags});});return true;
    }
    internal bool HandleKey(KeyEventArgs e){
        bool ctrl=e.KeyModifiers.HasFlag(KeyModifiers.Control),shift=e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        if(ctrl&&e.Key is Key.L or Key.K)FocusAddress();else if(ctrl&&e.Key==Key.T)NewTab();else if(ctrl&&e.Key==Key.W)Close(active);
        else if(ctrl&&e.Key==Key.Tab)Select(tabs[(tabs.IndexOf(active)+(shift?tabs.Count-1:1))%tabs.Count]);
        else if(e.Key==Key.F5||ctrl&&e.Key==Key.R)Reload();else if(e.KeyModifiers.HasFlag(KeyModifiers.Alt)&&e.Key is Key.Left or Key.Right)History(e.Key==Key.Right);
        else if(e.Key==Key.Escape&&active.Loading){active.Web?.Stop();active.Loading=false;Update();}else return false;return true;
    }
    sealed class ActionScope(Action close):IDisposable {public void Dispose()=>close();}
    internal IDisposable BeginMove(){
        moving++;if(moving>1)return new ActionScope(()=>moving--);
        var scopes=tabs.Where(t=>t.Web!=null).Select(t=>t.Web!.BeginReparenting(false)).ToArray();return new ActionScope(()=>{foreach(var scope in scopes)scope.Dispose();moving--;});
    }
    public void Dispose(){if(disposed)return;disposed=true;foreach(var tab in tabs){tab.Host.Children.Clear();if(OperatingSystem.IsWindows())tab.Policy?.Dispose();tab.Policy=null;}tabs.Clear();deck.Children.Clear();}
}
