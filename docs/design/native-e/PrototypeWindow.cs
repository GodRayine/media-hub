using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace MediaHub.NativeE;

sealed partial class PrototypeWindow : Window
{
    Grid root = null!, body = null!, overlay = null!;
    ContentControl center = new(), inspector = new();
    TextBox search = null!;
    Film selected = Samples.Films[0];
    string folder = "", page = "library", filter = "all", query = "";
    bool playing, details = true, reverse;
    bool downloadPaused;
    bool sidebarCollapsed;
    bool IsVideoPage=>page is "library" or "downloads" or "sites" or "player";
    Button sidebarToggle=null!;
    TextBlock footerSummary=null!;
    readonly Dictionary<string, Button> nav = new();
    public PrototypeWindow()
    {
        Title = "Media Hub - прототип E"; Width = 1360; Height = 880; MinWidth = 900; MinHeight = 620;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowDecorations = WindowDecorations.BorderOnly; ExtendClientAreaToDecorationsHint = true;
        Build();
        SizeChanged += (_, _) => { Adapt(); };
        KeyDown += (_, e) => {
            if (e.Key == Key.Escape && playerMenuLayer is {IsVisible:true,IsHitTestVisible:true}) { HidePlayerMenu(); e.Handled=true; }
            else if (e.Key == Key.Escape && playerFullscreen) { TogglePlayerFullscreen(); e.Handled=true; }
            else if (e.Key == Key.Escape && overlay.IsVisible&&overlay.IsHitTestVisible) { HideOverlay(); e.Handled = true; }
            else if (e.Key == Key.K && e.KeyModifiers == KeyModifiers.Control) { search.Focus(); e.Handled = true; }
            else if (e.Key == Key.Escape && page == "player") { Navigate("library"); e.Handled = true; }
            else if (e.Key == Key.F11 && page == "player") { TogglePlayerFullscreen();e.Handled=true; }
            else if (e.Key == Key.Space && page == "player" && FocusManager?.GetFocusedElement() is not (TextBox or Button)) { playing=!playing;RenderPlayer();e.Handled=true; }
        };
    }
    void Build()
    {
        center = new ContentControl(); inspector = new ContentControl{Name="PropertiesPane"};
        Background = Kit.Brush("bg"); Foreground = Kit.Brush("ink"); FontFamily = Kit.Font();
        playerMenuLayer=null;
        root = new Grid { RowDefinitions = new RowDefinitions("44,*,24") };
        root.Children.Add(TitleBar());
        body = new ShellGrid();
        var foldersHost=new Border{ClipToBounds=true,Name="VideoNavigationPane"};
        if(IsVideoPage){var folders=SideBar();folders.Width=200;foldersHost.Child=folders;}
        body.Children.Add(ModuleRail());Grid.SetColumn(foldersHost,1);body.Children.Add(foldersHost);
        Grid.SetColumn(center,2);body.Children.Add(center);Grid.SetColumn(inspector,3);body.Children.Add(inspector);
        inspector.ClipToBounds=true;
        Grid.SetRow(body,1); root.Children.Add(body);
        footerSummary=Kit.Text("","caption","muted");
        var foot = Kit.Panel(Kit.Grid("*,Auto",footerSummary,Kit.Text("Media\\","caption","muted")), "sidebar", new Thickness(16,0), new Thickness(0,1,0,0));
        Grid.SetRow(foot,2); root.Children.Add(foot);
        overlay = new Grid { Background = new SolidColorBrush(Color.Parse("#80000000")), IsVisible = false, ZIndex = 20 };
        Grid.SetRowSpan(overlay,3); root.Children.Add(overlay);
        KeyboardNavigation.SetTabNavigation(overlay, KeyboardNavigationMode.Cycle);
        root.Children.Add(ResizeEdges());
        Content = root; Render(); Adapt();
    }
    Control ResizeEdges()
    {
        var edges=new Grid{ZIndex=30};Grid.SetRowSpan(edges,3);
        void Edge(WindowDecorationsElementRole role,HorizontalAlignment h,VerticalAlignment v,double width=double.NaN,double height=double.NaN)
        {
            var e=new Border{Background=Brushes.Transparent,HorizontalAlignment=h,VerticalAlignment=v,Width=width,Height=height};
            WindowDecorationProperties.SetElementRole(e,role);edges.Children.Add(e);
        }
        Edge(WindowDecorationsElementRole.ResizeW,HorizontalAlignment.Left,VerticalAlignment.Stretch,6);
        Edge(WindowDecorationsElementRole.ResizeE,HorizontalAlignment.Right,VerticalAlignment.Stretch,6);
        Edge(WindowDecorationsElementRole.ResizeN,HorizontalAlignment.Stretch,VerticalAlignment.Top,height:6);
        Edge(WindowDecorationsElementRole.ResizeS,HorizontalAlignment.Stretch,VerticalAlignment.Bottom,height:6);
        Edge(WindowDecorationsElementRole.ResizeNW,HorizontalAlignment.Left,VerticalAlignment.Top,10,10);
        Edge(WindowDecorationsElementRole.ResizeNE,HorizontalAlignment.Right,VerticalAlignment.Top,10,10);
        Edge(WindowDecorationsElementRole.ResizeSW,HorizontalAlignment.Left,VerticalAlignment.Bottom,10,10);
        Edge(WindowDecorationsElementRole.ResizeSE,HorizontalAlignment.Right,VerticalAlignment.Bottom,10,10);
        edges.IsVisible=WindowState==WindowState.Normal;
        PropertyChanged+=(_,e)=>{if(e.Property==WindowStateProperty)edges.IsVisible=WindowState==WindowState.Normal;};return edges;
    }
    Control TitleBar()
    {
        sidebarToggle=Kit.IconButton(sidebarCollapsed?"Развернуть боковую панель":"Свернуть боковую панель","menu-2",ToggleSidebar);
        var brand = Kit.Row(10,sidebarToggle,Kit.Text("Media Hub","section")); brand.Margin = new Thickness(8,0,0,0);
        search = new TextBox { Text = query, PlaceholderText = "Поиск в медиатеке", FontFamily = Kit.Font(), FontSize = 14, Height = 36,
            VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(12,6), CornerRadius = new CornerRadius(4), MaxWidth = 360 };
        AutomationProperties.SetName(search,"Поиск в медиатеке"); WindowDecorationProperties.SetElementRole(search,WindowDecorationsElementRole.User);
        search.TextChanged += (_,_) => { query = search.Text ?? ""; if (page == "library") RenderLibrary(); };
        var controls = Kit.Row(0,
            Kit.IconButton("Сменить тему","sun",ToggleTheme),
            Caption("Свернуть","M0,6 H12",WindowDecorationsElementRole.MinimizeButton,()=>WindowState=WindowState.Minimized),
            Caption("Развернуть или восстановить","M0,0 H12 V12 H0 Z",WindowDecorationsElementRole.MaximizeButton,()=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized),
            Caption("Закрыть прототип","M0,0 L12,12 M12,0 L0,12",WindowDecorationsElementRole.CloseButton,Close));
        var header = Kit.Panel(Kit.Grid("264,*,168",brand,search,controls),"sidebar",new Thickness(0),new Thickness(0,0,0,1));
        WindowDecorationProperties.SetElementRole(header,WindowDecorationsElementRole.TitleBar); return header;
    }
    Button Caption(string name,string geometry,WindowDecorationsElementRole role,Action action)
    {
        var b = Kit.Button(name,action,flat:true); b.Width=44;b.Padding=new Thickness(0);
        b.Content=new Avalonia.Controls.Shapes.Path { Data=Geometry.Parse(geometry),Stroke=Kit.Brush("ink"),StrokeThickness=1.2,Width=12,Height=12 };
        WindowDecorationProperties.SetElementRole(b,role); return b;
    }
    Control ModuleRail()
    {
        Button Module(string title,string icon,Action action,bool active=false)
        {
            var b=Kit.Button(title,action,flat:true); b.Content=sidebarCollapsed?Kit.Icon(icon):Kit.Column(4,Kit.Icon(icon),Kit.Text(title,"caption"));
            b.HorizontalContentAlignment=HorizontalAlignment.Center; b.MinHeight=sidebarCollapsed?40:56; b.Width=sidebarCollapsed?44:76; b.Padding=new Thickness(2);ToolTip.SetTip(b,title);
            b.Background=Kit.Brush(active?"surface":"rail"); b.BorderThickness=new Thickness(active?3:0,0,0,0);b.BorderBrush=Kit.Brush("accent");return b;
        }
        var top=Kit.Column(4,Module("Видео","movie",()=>Navigate("library"),IsVideoPage),Module("Документы","file-text",()=>Navigate("documents"),page=="documents"));
        var bottom=Kit.Column(4,Module("Модули","layout-grid",ShowModules),Module("Настройки","settings",()=>Navigate("settings"),page=="settings"));
        var p=new Grid{RowDefinitions=new RowDefinitions("Auto,*,Auto"),Margin=new Thickness(4,12)};
        p.Children.Add(top);Grid.SetRow(bottom,2);p.Children.Add(bottom);var rail=Kit.Panel(p,"rail",new Thickness(0),new Thickness(0,0,1,0));rail.ClipToBounds=true;return rail;
    }
    void ToggleSidebar()
    {
        sidebarCollapsed=!sidebarCollapsed;
        body.Children[0]=ModuleRail();
        var label=sidebarCollapsed?"Развернуть боковую панель":"Свернуть боковую панель";
        AutomationProperties.SetName(sidebarToggle,label);ToolTip.SetTip(sidebarToggle,label);
        // Keep the content/scroll/editor/player instances while the two columns move.
        Adapt(true);
    }
    void Navigate(string target){page=target; Build();Motion.Enter(center);}
    void Render()
    {
        inspector.Content=null;
        if(page=="library") RenderLibrary();
        else if(page=="downloads") RenderDownloads();
        else if(page=="player"){RenderPlayer();RenderPlayerFiles();}
        else RenderUtility();
        if(page!="library")footerSummary.Text=$"{Samples.Films.Length} видео     Папки и файлы на этом компьютере";
        Adapt();
    }
    void Adapt(bool animate=false)
    {
        if(body==null)return;
        ((ShellGrid)body).SetPanels(playerFullscreen?0:sidebarCollapsed?52:84,!IsVideoPage||playerFullscreen||sidebarCollapsed?0:200,
            page=="library"?(details?312:32):page=="player"&&playerFilesOpen?PlayerFilesWidth:0,animate);
        body.Children[1].IsHitTestVisible=IsVideoPage&&!sidebarCollapsed&&!playerFullscreen;
        root.RowDefinitions[0].Height=new GridLength(playerFullscreen?0:44);
        root.Children[0].IsVisible=!playerFullscreen;
        root.RowDefinitions[2].Height=new GridLength(playerFullscreen?0:24);
        root.Children[2].IsVisible=!playerFullscreen;
        body.Children[0].IsVisible=!playerFullscreen;
    }
    void ToggleTheme()
    { Kit.Dark=!Kit.Dark;Application.Current!.RequestedThemeVariant=Kit.Dark?ThemeVariant.Dark:ThemeVariant.Light;Application.Current.Resources["SystemAccentColor"]=((SolidColorBrush)Kit.Brush("accent")).Color;Build(); }
}
