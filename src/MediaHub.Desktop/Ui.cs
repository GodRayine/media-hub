using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using MediaHub.Extensibility;
using System.Globalization;
using System.Xml.Linq;
namespace MediaHub.Desktop;

static class Ui {
    public static double Scale { get; set; }=1;
    public static double MinimumControlHeight {get;set;}=32;
    public static string AssetDirectory {get;set;}=Path.Combine(AppContext.BaseDirectory,"assets");
    static readonly Dictionary<string,Bitmap> images=new(StringComparer.Ordinal);
    public static TextBlock Text(string text,string role="body")=>Typography.Text(text,role);
    public static CheckBox Check(string label,bool value=false){
        var caption=Text(label,"control");caption.VerticalAlignment=VerticalAlignment.Center;caption.ClearValue(TextBlock.ForegroundProperty);
        var check=new CheckBox{Content=caption,IsChecked=value,MinHeight=Math.Max(44,MinimumControlHeight),VerticalContentAlignment=VerticalAlignment.Center};
        // Fluent 12.1.6 fixes the indicator's 32dip container to Top. Align the
        // existing template part; retain all Fluent check/focus/disabled states.
        check.TemplateApplied+=(_,e)=>{if(e.NameScope.Find<Border>("NormalRectangle")?.GetVisualParent() is Grid indicator)indicator.VerticalAlignment=VerticalAlignment.Center;};
        AutomationProperties.SetName(check,label);return check;
    }
    public static StackPanel Column(double gap,params Control[] children){var p=new StackPanel{Spacing=gap};foreach(var c in children)p.Children.Add(c);return p;}
    public static Control Row(params Control[] children){var p=new WrapPanel{Orientation=Orientation.Horizontal};foreach(var c in children){c.Margin=new Thickness(0,0,12,8);p.Children.Add(c);}return p;}
    public static Button Button(string label,Action action,string style="secondary",string role="control"){
        var caption=Text(label,role);caption.ClearValue(TextBlock.ForegroundProperty);caption.TextAlignment=role=="title"?TextAlignment.Left:TextAlignment.Center;caption.VerticalAlignment=VerticalAlignment.Center;
        var b=new Button{Content=caption,MinHeight=MinimumControlHeight,MaxWidth=double.PositiveInfinity,FontSize=Typography.Size("control"),VerticalContentAlignment=VerticalAlignment.Center};
        Avalonia.Controls.Chrome.WindowDecorationProperties.SetElementRole(b,Avalonia.Input.WindowDecorationsElementRole.User);
        b.Classes.Add(style);AutomationProperties.SetName(b,label);ToolTip.SetTip(b,label);b.Click+=(_,_)=>action();return b;
    }
    public static Button IconButton(string label,string icon,Action action){var b=Button(label,action,"flat");b.Content=Icon(icon);b.Width=MinimumControlHeight;b.Height=MinimumControlHeight;b.Padding=new Thickness(0);return b;}
    public static Grid Grid(string columns,params Control[] children){var g=new Grid{ColumnDefinitions=new ColumnDefinitions(columns)};for(int i=0;i<children.Length;i++){Avalonia.Controls.Grid.SetColumn(children[i],i);g.Children.Add(children[i]);}return g;}
    public static StackPanel Inline(double gap,params Control[] children){var s=Column(gap,children);s.Orientation=Orientation.Horizontal;s.VerticalAlignment=VerticalAlignment.Center;return s;}
    public static ScrollViewer Scroll(Control child)=>new(){Content=new Border{Child=child,Padding=new Thickness(0,0,12,0)},AllowAutoHide=false,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
    public static Slider CompactSlider(){var s=new Slider{Height=32,MinHeight=0,Padding=new Thickness(0),VerticalAlignment=VerticalAlignment.Center};s.Resources["SliderPreContentMargin"]=new GridLength(6);s.Resources["SliderPostContentMargin"]=new GridLength(6);return s;}
    public static Control IconLabel(string icon,string label){
        var row=new Grid{ColumnDefinitions=new ColumnDefinitions("Auto,*"),VerticalAlignment=VerticalAlignment.Center};
        var image=Icon(icon);image.Margin=new Thickness(0,0,12,0);image.VerticalAlignment=VerticalAlignment.Center;row.Children.Add(image);
        var text=Text(label,"control");text.VerticalAlignment=VerticalAlignment.Center;Avalonia.Controls.Grid.SetColumn(text,1);row.Children.Add(text);return row;
    }
    public static Border Box(Control child,string surface="surface",double padding=16)=>new(){Child=child,Padding=new Thickness(padding),Background=AppTheme.Brush(surface),BorderBrush=AppTheme.Brush("divider"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(4)};
    public static Image Image(string key,string alt,double height){
        if(!System.Text.RegularExpressions.Regex.IsMatch(key,"^[a-z0-9-]+$"))throw new InvalidDataException("Invalid shared image key");
        if(!images.TryGetValue(key,out var bitmap)){bitmap=new Bitmap(Path.Combine(AssetDirectory,key+".webp"));images[key]=bitmap;}
        var image=new Image{Source=bitmap,Height=height,Stretch=Stretch.UniformToFill,ClipToBounds=true};AutomationProperties.SetName(image,alt);return image;
    }
    public static Control Icon(string key,string color="ink") {
        if(!System.Text.RegularExpressions.Regex.IsMatch(key,"^[a-z0-9-]+$"))return Text("");
        if(key=="menu")key="menu-2";
        var path=Path.Combine(AssetDirectory,"icons",key+".svg");
        if(!File.Exists(path)){
            System.Diagnostics.Debug.WriteLine("Missing UI icon: "+key);
            var fallback=new DrawingGroup();
            fallback.Children.Add(new GeometryDrawing{Geometry=new RectangleGeometry(new Rect(3,3,18,18)),Pen=new Pen(AppTheme.Brush(color),2)});
            fallback.Children.Add(new GeometryDrawing{Geometry=Geometry.Parse("M9 8 C9 4 17 4 17 9 C17 12 12 11 12 15 M12 18 L12 19"),Pen=new Pen(AppTheme.Brush(color),2)});
            return new Image{Source=new DrawingImage(fallback),Width=16,Height=16,Stretch=Stretch.Uniform,IsHitTestVisible=false};
        }
        var svg=XDocument.Load(path);var group=new DrawingGroup();
        double Number(XElement e,string n)=>double.Parse(e.Attribute(n)?.Value??"0",CultureInfo.InvariantCulture);
        foreach(var e in svg.Root!.Elements()){
            if(e.Attribute("stroke")?.Value=="none")continue;
            Geometry? geometry=e.Name.LocalName switch {
                "path"=>Geometry.Parse(e.Attribute("d")!.Value),
                "circle"=>new EllipseGeometry(new Rect(Number(e,"cx")-Number(e,"r"),Number(e,"cy")-Number(e,"r"),2*Number(e,"r"),2*Number(e,"r"))),
                "rect"=>new RectangleGeometry(new Rect(Number(e,"x"),Number(e,"y"),Number(e,"width"),Number(e,"height"))),
                "line"=>new LineGeometry(new Point(Number(e,"x1"),Number(e,"y1")),new Point(Number(e,"x2"),Number(e,"y2"))),_=>null};
            if(geometry!=null)group.Children.Add(new GeometryDrawing{Geometry=geometry,Pen=new Pen(AppTheme.Brush(color),2){LineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round}});
        }
        return new Image{Source=new DrawingImage(group),Width=16,Height=16,Stretch=Stretch.Uniform,IsHitTestVisible=false};
    }
}
