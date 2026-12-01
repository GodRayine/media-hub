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
    static readonly Dictionary<string,Bitmap> images=new(StringComparer.Ordinal);
    public static TextBlock Text(string text,string role="body")=>Typography.Text(text,role);
    public static CheckBox Check(string label,bool value=false){
        var caption=Text(label,"control");caption.VerticalAlignment=VerticalAlignment.Center;caption.ClearValue(TextBlock.ForegroundProperty);
        var check=new CheckBox{Content=caption,IsChecked=value,MinHeight=44,VerticalContentAlignment=VerticalAlignment.Center};
        // Fluent 12.1.6 fixes the indicator's 32dip container to Top. Align the
        // existing template part; retain all Fluent check/focus/disabled states.
        check.TemplateApplied+=(_,e)=>{if(e.NameScope.Find<Border>("NormalRectangle")?.GetVisualParent() is Grid indicator)indicator.VerticalAlignment=VerticalAlignment.Center;};
        AutomationProperties.SetName(check,label);return check;
    }
    public static StackPanel Column(double gap,params Control[] children){var p=new StackPanel{Spacing=gap};foreach(var c in children)p.Children.Add(c);return p;}
    public static Control Row(params Control[] children){var p=new WrapPanel{Orientation=Orientation.Horizontal};foreach(var c in children){c.Margin=new Thickness(0,0,12,8);p.Children.Add(c);}return p;}
    public static Button Button(string label,Action action,string style="secondary",string role="control"){
        var caption=Text(label,role);caption.ClearValue(TextBlock.ForegroundProperty);caption.TextAlignment=role=="title"?TextAlignment.Left:TextAlignment.Center;caption.VerticalAlignment=VerticalAlignment.Center;
        var b=new Button{Content=caption,MinHeight=44,MaxWidth=double.PositiveInfinity,FontSize=Typography.Size("control"),VerticalContentAlignment=VerticalAlignment.Center};
        Avalonia.Controls.Chrome.WindowDecorationProperties.SetElementRole(b,Avalonia.Input.WindowDecorationsElementRole.User);
        b.Classes.Add(style);AutomationProperties.SetName(b,label);ToolTip.SetTip(b,label);b.Click+=(_,_)=>action();return b;
    }
    public static Control IconLabel(string icon,string label){
        var row=new Grid{ColumnDefinitions=new ColumnDefinitions("Auto,*"),VerticalAlignment=VerticalAlignment.Center};
        var image=Icon(icon);image.Margin=new Thickness(0,0,12,0);image.VerticalAlignment=VerticalAlignment.Center;row.Children.Add(image);
        var text=Text(label,"control");text.VerticalAlignment=VerticalAlignment.Center;Grid.SetColumn(text,1);row.Children.Add(text);return row;
    }
    public static Border Box(Control child,string surface="surface",double padding=16)=>new(){Child=child,Padding=new Thickness(padding),Background=AppTheme.Brush(surface),BorderBrush=AppTheme.Brush("divider"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12)};
    public static Image Image(string key,string alt,double height){
        if(!System.Text.RegularExpressions.Regex.IsMatch(key,"^[a-z0-9-]+$"))throw new InvalidDataException("Invalid shared image key");
        if(!images.TryGetValue(key,out var bitmap)){bitmap=new Bitmap(Path.Combine(AppContext.BaseDirectory,"assets",key+".webp"));images[key]=bitmap;}
        var image=new Image{Source=bitmap,Height=height,Stretch=Stretch.UniformToFill,ClipToBounds=true};AutomationProperties.SetName(image,alt);return image;
    }
    public static Control Icon(string key) {
        if(!System.Text.RegularExpressions.Regex.IsMatch(key,"^[a-z0-9-]+$"))return Text("");
        var path=Path.Combine(AppContext.BaseDirectory,"assets/icons",key+".svg");
        if(!File.Exists(path))return Text("");
        var svg=XDocument.Load(path);var group=new DrawingGroup();
        double Number(XElement e,string n)=>double.Parse(e.Attribute(n)?.Value??"0",CultureInfo.InvariantCulture);
        foreach(var e in svg.Root!.Elements()){
            if(e.Attribute("stroke")?.Value=="none")continue;
            Geometry? geometry=e.Name.LocalName switch {
                "path"=>Geometry.Parse(e.Attribute("d")!.Value),
                "circle"=>new EllipseGeometry(new Rect(Number(e,"cx")-Number(e,"r"),Number(e,"cy")-Number(e,"r"),2*Number(e,"r"),2*Number(e,"r"))),
                "rect"=>new RectangleGeometry(new Rect(Number(e,"x"),Number(e,"y"),Number(e,"width"),Number(e,"height"))),
                "line"=>new LineGeometry(new Point(Number(e,"x1"),Number(e,"y1")),new Point(Number(e,"x2"),Number(e,"y2"))),_=>null};
            if(geometry!=null)group.Children.Add(new GeometryDrawing{Geometry=geometry,Pen=new Pen(AppTheme.Brush("ink"),2){LineCap=PenLineCap.Round,LineJoin=PenLineJoin.Round}});
        }
        return new Image{Source=new DrawingImage(group),Width=20,Height=20,Stretch=Stretch.Uniform,IsHitTestVisible=false};
    }
}
