using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Layout;
using MediaHub.Extensibility;
namespace MediaHub.Desktop;

public sealed partial class ShellWindow {
    bool sidebarCollapsed,libraryDetails=true;
    ShellGrid shellBody=null!;
    ContentControl sectionHost=null!;
    TextBlock summary=null!;
    Button sidebarToggle=null!;
    internal bool LibraryDetails{get=>libraryDetails;set=>libraryDetails=value;}
    string ActiveSection=>Registry.Pages.FirstOrDefault(p=>p.Contribution.Id==pageId)?.Contribution.SectionId??"";
    void BuildShell(){
        ExitPlayerFullscreen();DetachPlayerForRender();CaptureScrollOffset();scrollRestorePending=true;
        if(pageId.Length==0||!pageId.StartsWith('@')&&!Registry.Pages.Any(p=>p.Contribution.Id==pageId))pageId=Registry.Sections.Select(s=>Registry.Home(s.Contribution.Id)).FirstOrDefault(p=>p!=null)??"@extensions";
        compact=ClientSize.Width>0&&ClientSize.Width<1040;
        var root=new Grid{RowDefinitions=new RowDefinitions("44,*,24"),Background=AppTheme.Brush("bg")};
        root.Children.Add(Header());shellBody=new ShellGrid();
        shellBody.Children.Add(Sidebar());sectionHost=new ContentControl{ClipToBounds=true};Grid.SetColumn(sectionHost,1);shellBody.Children.Add(sectionHost);
        pageHost=new ContentControl{HorizontalContentAlignment=HorizontalAlignment.Stretch,VerticalContentAlignment=VerticalAlignment.Stretch};Grid.SetColumn(pageHost,2);shellBody.Children.Add(pageHost);
        Grid.SetRow(shellBody,1);root.Children.Add(shellBody);
        summary=Ui.Text(notice,"caption");summary.VerticalAlignment=VerticalAlignment.Center;summary.TextWrapping=Avalonia.Media.TextWrapping.NoWrap;summary.TextTrimming=Avalonia.Media.TextTrimming.CharacterEllipsis;var foot=new Border{Child=summary,Padding=new Thickness(16,0),Background=AppTheme.Brush("sidebar"),BorderBrush=AppTheme.Brush("divider"),BorderThickness=new Thickness(0,1,0,0)};Grid.SetRow(foot,2);root.Children.Add(foot);
        layers=new Grid{Margin=OffScreenMargin};screen=root;layers.Children.Add(root);layers.Children.Add(ResizeGrips());Content=layers;
        RenderPage();AdaptNavigation();ScheduleSave();
    }
    void AdaptNavigation(bool animate=false)=>shellBody.SetPanels(sidebarCollapsed?52:84,sidebarCollapsed||sectionHost.Content==null?0:200,0,animate);
    void ToggleSidebar(){sidebarCollapsed=!sidebarCollapsed;shellBody.Children[0]=Sidebar();var label=sidebarCollapsed?"Развернуть боковую панель":"Свернуть боковую панель";AutomationProperties.SetName(sidebarToggle,label);ToolTip.SetTip(sidebarToggle,label);AdaptNavigation(true);ScheduleSave();}
    Control Sidebar(){
        Button Module(string title,string icon,Action action,bool selected){var b=Ui.Button(title,action,selected?"active":"flat");b.Content=sidebarCollapsed?Ui.Icon(icon):Ui.Column(4,Ui.Icon(icon),Ui.Text(title,"caption"));b.Width=sidebarCollapsed?44:76;b.MinHeight=sidebarCollapsed?40:56;b.Padding=new Thickness(2);b.HorizontalContentAlignment=HorizontalAlignment.Center;b.BorderThickness=new Thickness(selected?3:0,0,0,0);b.BorderBrush=AppTheme.Brush("accent");b.Background=AppTheme.Brush(selected?"surface":"rail");return b;}
        var top=Ui.Column(4);foreach(var s in Registry.Sections){var item=s.Contribution;top.Children.Add(Module(item.Title,item.Icon,()=>{var home=Registry.Home(item.Id);if(home!=null)Navigate(home);},ActiveSection==item.Id));}
        var bottom=Ui.Column(4,Module("Модули","layout-grid",()=>HostPage("@extensions"),pageId=="@extensions"),Module("Настройки","settings",()=>HostPage("@settings"),pageId is "@settings" or "@style"));
        var grid=new Grid{RowDefinitions=new RowDefinitions("Auto,*,Auto"),Margin=new Thickness(4,12)};grid.Children.Add(top);Grid.SetRow(bottom,2);grid.Children.Add(bottom);return new Border{Child=grid,Background=AppTheme.Brush("rail"),ClipToBounds=true};
    }
    Control Header(){
        sidebarToggle=Ui.IconButton(sidebarCollapsed?"Развернуть боковую панель":"Свернуть боковую панель","menu-2",ToggleSidebar);
        var brand=Ui.Inline(10,sidebarToggle,Ui.Text("Media Hub","section"));brand.Margin=new Thickness(8,0,0,0);
        searchBox=new TextBox{Text=query,PlaceholderText="Поиск в разделе",MaxWidth=360,Height=36,MinHeight=0,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(12,6)};
        AutomationProperties.SetName(searchBox,"Поиск в разделе");WindowDecorationProperties.SetElementRole(searchBox,WindowDecorationsElementRole.User);
        searchBox.TextChanged+=(_,_)=>{query=searchBox.Text??"";RenderPage();};
        var controls=Ui.Inline(0,Ui.IconButton("Сменить тему","sun",()=>{ChangeTheme(!AppTheme.Dark);}),WindowControls());
        var h=new Border{Child=Ui.Grid("264,*,164",brand,searchBox,controls),Background=AppTheme.Brush("sidebar"),BorderBrush=AppTheme.Brush("divider"),BorderThickness=new Thickness(0,0,0,1)};WindowDecorationProperties.SetElementRole(h,WindowDecorationsElementRole.TitleBar);return h;
    }
    void UpdateSectionSidebar(){
        var section=Registry.Sections.FirstOrDefault(s=>s.Contribution.Id==ActiveSection);
        if(section?.Contribution.Sidebar is {} build){try{var c=Context(section.OwnerId);var node=build(c);if(node.Arguments.TryGetValue("summary",out var text))Summary(text);var content=Ui.Column(12,renderer.Render(node,c,172));
            foreach(var item in Registry.Navigation.Where(n=>n.Contribution.SectionId==ActiveSection&&n.OwnerId!=section.OwnerId)){var route=item.Contribution;content.Children.Add(Ui.Button(route.Title,()=>Navigate(route.PageId),pageId==route.PageId?"active":"flat"));}
            sectionHost.Content=new Border{Child=Ui.Scroll(content),Width=200,Background=AppTheme.Brush("sidebar"),Padding=new Thickness(8,12)};}catch(Exception error)when(error is not OutOfMemoryException){_ =ReportErrorAsync("ui.sidebar-failed",error);sectionHost.Content=Ui.Text("Панель раздела недоступна.","error");}}
        else sectionHost.Content=null;
        AdaptNavigation();
    }
    void HostPage(string id){if(deferredPackageRoute!=null)startupNavigation=true;CloseOverlay(false);pageId=id;BuildShell();}
    internal void Summary(string text){if(summary!=null){summary.Text=string.IsNullOrEmpty(notice)?text:notice+" · "+text;ToolTip.SetTip(summary,summary.Text);}}
    Control ExtensionNavigation(Control body){
        var section=Registry.Sections.FirstOrDefault(s=>s.Contribution.Id==ActiveSection);if(section==null||section.Contribution.Sidebar!=null)return body;
        var extras=Registry.Navigation.Where(n=>n.Contribution.SectionId==ActiveSection&&n.OwnerId!=section.OwnerId).ToArray();if(extras.Length==0)return body;
        var menu=Ui.Button("Дополнения",()=>{
            var pages=Registry.Navigation.Where(n=>n.Contribution.SectionId==ActiveSection).Select(n=>n.Contribution).ToArray();
            ShowOverlay("Функции раздела",Ui.Column(8,pages.Select(p=>(Control)Ui.Button(p.Title,()=>{CloseOverlay();Navigate(p.PageId);},pageId==p.PageId?"active":"flat")).ToArray()));
        });
        var wrapper=new Grid{RowDefinitions=new RowDefinitions("Auto,*"),Name="Workspace",ClipToBounds=true};wrapper.Children.Add(new Border{Child=menu,Padding=new Thickness(20,8)});
        bool workspace=body is LocalPlayer or DocumentReader||body.Name=="Workspace";var slot=new Border{Child=workspace?body:Ui.Scroll(new Border{Child=body,Padding=new Thickness(24)})};Grid.SetRow(slot,1);wrapper.Children.Add(slot);return wrapper;
    }
}
