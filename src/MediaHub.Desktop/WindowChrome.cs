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
        var row=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0),ZIndex=10};
        row.Children.Add(minimize);row.Children.Add(maximizeButton);row.Children.Add(close);return row;
    }
}
