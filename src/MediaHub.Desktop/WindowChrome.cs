using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Path = Avalonia.Controls.Shapes.Path;
namespace MediaHub.Desktop;

public sealed partial class ShellWindow {
    Button? maximizeButton;
    Grid? resizeGrips;
    static Control ChromeIcon(string geometry)=>new Path {
        Data=Geometry.Parse(geometry),Stroke=AppTheme.Brush("ink"),StrokeThickness=1.25,
        Width=12,Height=12,Stretch=Stretch.None,IsHitTestVisible=false,
        HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center
    };
    void UpdateWindowControls(){
        if(resizeGrips!=null)resizeGrips.IsVisible=WindowState==WindowState.Normal;
        if(maximizeButton==null)return;
        var maximized=WindowState==WindowState.Maximized;
        maximizeButton.Content=ChromeIcon(maximized?"M3,0 H12 V9 H9 M0,3 H9 V12 H0 Z":"M0,0 H12 V12 H0 Z");
        var label=maximized?"Восстановить окно":"Развернуть окно";
        AutomationProperties.SetName(maximizeButton,label);ToolTip.SetTip(maximizeButton,label);
    }
    Control ResizeGrips(){
        resizeGrips=new Grid{ZIndex=20,IsVisible=WindowState==WindowState.Normal};
        void Grip(WindowDecorationsElementRole role,HorizontalAlignment h,VerticalAlignment v,double width=double.NaN,double height=double.NaN){
            var grip=new Border{Background=Brushes.Transparent,HorizontalAlignment=h,VerticalAlignment=v,Width=width,Height=height};
            WindowDecorationProperties.SetElementRole(grip,role);resizeGrips.Children.Add(grip);
        }
        Grip(WindowDecorationsElementRole.ResizeW,HorizontalAlignment.Left,VerticalAlignment.Stretch,6);
        Grip(WindowDecorationsElementRole.ResizeE,HorizontalAlignment.Right,VerticalAlignment.Stretch,6);
        Grip(WindowDecorationsElementRole.ResizeN,HorizontalAlignment.Stretch,VerticalAlignment.Top,height:6);
        Grip(WindowDecorationsElementRole.ResizeS,HorizontalAlignment.Stretch,VerticalAlignment.Bottom,height:6);
        Grip(WindowDecorationsElementRole.ResizeNW,HorizontalAlignment.Left,VerticalAlignment.Top,10,10);
        Grip(WindowDecorationsElementRole.ResizeNE,HorizontalAlignment.Right,VerticalAlignment.Top,10,10);
        Grip(WindowDecorationsElementRole.ResizeSW,HorizontalAlignment.Left,VerticalAlignment.Bottom,10,10);
        Grip(WindowDecorationsElementRole.ResizeSE,HorizontalAlignment.Right,VerticalAlignment.Bottom,10,10);
        return resizeGrips;
    }
    Control WindowControls(){
        Button Caption(string label,string icon,WindowDecorationsElementRole role,Action action){
            var button=Ui.Button(label,action,"flat");button.Content=ChromeIcon(icon);
            button.Width=44;button.Height=44;button.Padding=new Thickness(0);button.CornerRadius=new CornerRadius(6);
            WindowDecorationProperties.SetElementRole(button,role);button.Classes.Add("window-control");return button;
        }
        var minimize=Caption("Свернуть окно","M0,6 H12",WindowDecorationsElementRole.MinimizeButton,()=>WindowState=WindowState.Minimized);
        maximizeButton=Caption("Развернуть окно","M0,0 H12 V12 H0 Z",WindowDecorationsElementRole.MaximizeButton,()=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized);
        var close=Caption("Закрыть окно","M0,0 L12,12 M12,0 L0,12",WindowDecorationsElementRole.CloseButton,Close);
        UpdateWindowControls();
        var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,IsWorkspace?0:compact?8:16,8,0),ZIndex=10};
        row.Children.Add(minimize);row.Children.Add(maximizeButton);row.Children.Add(close);return row;
    }
    Control WorkspaceHeader(){
        searchBox=null;
        var menu=Ui.Button("Разделы",()=>ShowOverlay("Разделы",Ui.Column(8,Registry.Sections.Select(s=>(Control)Ui.Button(s.Contribution.Title,()=>{var home=Registry.Home(s.Contribution.Id);if(home!=null)Navigate(home);},"flat")).ToArray())),"flat");
        menu.Width=44;menu.Padding=new Thickness(0);menu.Content=Ui.Icon(compact?"menu-2":"movie");
        var label=Ui.Text("Видео / Браузер","label");label.VerticalAlignment=VerticalAlignment.Center;label.TextWrapping=TextWrapping.NoWrap;label.TextTrimming=TextTrimming.CharacterEllipsis;
        var row=new Grid{ColumnDefinitions=new("44,*,132"),Height=44,Margin=new Thickness(8,0)};row.Children.Add(menu);Grid.SetColumn(label,1);row.Children.Add(label);
        var header=new Border{Child=row,Background=AppTheme.Brush("sidebar")};WindowDecorationProperties.SetElementRole(header,WindowDecorationsElementRole.TitleBar);return header;
    }
    Control Header(){
        if(IsWorkspace)return WorkspaceHeader();
        var selected=Registry.Pages.FirstOrDefault(p=>p.Contribution.Id==pageId);
        var section=Registry.Sections.FirstOrDefault(s=>s.Contribution.Id==selected?.Contribution.SectionId);
        searchBox=new TextBox{Text=query,FontSize=Typography.Size("input"),PlaceholderText=compact?"Поиск":"Поиск в разделе · Ctrl K",MinWidth=0,MaxWidth=380,HorizontalAlignment=HorizontalAlignment.Stretch};
        AutomationProperties.SetName(searchBox,"Поиск в разделе");
        WindowDecorationProperties.SetElementRole(searchBox,WindowDecorationsElementRole.User);
        searchBox.TextChanged+=(_,_)=>{query=searchBox.Text??"";RenderPage();};
        Control content;
        if(compact){
            var menu=Ui.Button("Разделы",()=>ShowOverlay("Разделы",Ui.Column(8,Registry.Sections.Select(s=>(Control)Ui.Button(s.Contribution.Title,()=>{var home=Registry.Home(s.Contribution.Id);if(home!=null)Navigate(home);},"flat")).Concat([Ui.Button("Расширения",()=>HostPage("@extensions"),"flat"),Ui.Button("Настройки",()=>HostPage("@settings"),"flat")]).ToArray())),"flat");
            menu.Content=ChromeIcon("M0,1 H12 M0,6 H12 M0,11 H12");menu.Width=44;menu.Padding=new Thickness(0);
            var back=Ui.Button("Назад",Back,"flat");back.Content=Ui.Icon("arrow-left");back.Width=44;back.Padding=new Thickness(0);
            var row=new Grid{ColumnDefinitions=new ColumnDefinitions("44,44,*,132"),MinHeight=44};row.Children.Add(menu);Grid.SetColumn(back,1);row.Children.Add(back);
            content=Ui.Column(8,row,searchBox);content.Margin=new Thickness(16,8,8,8);
        }else{
            var row=new Grid{ColumnDefinitions=new ColumnDefinitions("*,*,Auto,132"),Margin=new Thickness(40,16,8,16)};
            var label=Ui.Text(section?.Contribution.Title??(pageId is "@settings" or "@style"?"Настройки":"Расширения"),"label");label.VerticalAlignment=VerticalAlignment.Center;row.Children.Add(label);
            Grid.SetColumn(searchBox,1);row.Children.Add(searchBox);
            if(section!=null){var adds=Registry.Actions(section.Contribution.Id+":add",new Dictionary<string,string>());if(adds.Count>0){var a=adds[0];var add=Ui.Button(a.Contribution.Title,()=>Guard(()=>a.Contribution.Execute(Context(a.OwnerId),new Dictionary<string,string>())));add.Margin=new Thickness(24,0,16,0);Grid.SetColumn(add,2);row.Children.Add(add);}}
            content=row;
        }
        var header=new Border{Child=content,Background=AppTheme.Brush("bg"),BorderBrush=AppTheme.Brush("divider"),BorderThickness=new Thickness(0,0,0,1)};
        WindowDecorationProperties.SetElementRole(header,WindowDecorationsElementRole.TitleBar);return header;
    }
}
