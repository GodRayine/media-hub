using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace MediaHub.NativeE;

// Proposal tokens are deliberately isolated from the accepted runtime D.1 system.
static class Kit
{
    static readonly JsonElement tokens = JsonDocument.Parse(AssetLoader.Open(new Uri("avares://MediaHub.NativeE/tokens.json"))).RootElement;
    static readonly Dictionary<string, Bitmap> images = new();
    public static bool Dark;
    public static IBrush Brush(string key) => new SolidColorBrush(Color.Parse(tokens.GetProperty("themes").GetProperty(Dark ? "dark" : "light").GetProperty(key).GetString()!));
    public static FontFamily Font(string family = "ui") => new($"avares://MediaHub.NativeE/Assets/{(family == "ui" ? "Golos.ttf#Golos Text" : "Literata.ttf#Literata")}");
    public static TextBlock Text(string text, string role = "body", string color = "ink")
    {
        var r = tokens.GetProperty("roles").GetProperty(role);
        return new TextBlock { Text = text, FontFamily = Font(r.GetProperty("family").GetString()!), FontSize = r.GetProperty("size").GetDouble(),
            FontWeight = (FontWeight)r.GetProperty("weight").GetInt32(), Foreground = Brush(color), TextWrapping = TextWrapping.Wrap,
            LineHeight = role switch { "display"=>34, "page"=>32, "section"=>24, "title"=>24, "caption"=>18, _=>22 },
            VerticalAlignment = VerticalAlignment.Center };
    }
    public static void Install(Application app)
    {
        app.RequestedThemeVariant = Dark ? ThemeVariant.Dark : ThemeVariant.Light;
        app.Resources["SystemAccentColor"] = ((SolidColorBrush)Brush("accent")).Color;
        var basic = new Style(s => s.OfType<Button>());
        basic.Setters.Add(new Setter(Avalonia.Controls.Button.FontFamilyProperty, Font()));
        basic.Setters.Add(new Setter(Avalonia.Controls.Button.FontSizeProperty, 13d));
        basic.Setters.Add(new Setter(Avalonia.Controls.Button.MinHeightProperty, 32d));
        basic.Setters.Add(new Setter(Avalonia.Controls.Button.CornerRadiusProperty, new CornerRadius(4)));
        basic.Setters.Add(new Setter(Avalonia.Controls.Button.VerticalContentAlignmentProperty, VerticalAlignment.Center));
        basic.Setters.Add(new Setter(Avalonia.Controls.Button.PaddingProperty, new Thickness(10, 4)));
        app.Styles.Add(basic);
    }
    public static Button Button(string label, Action action, string? icon = null, bool primary = false, bool flat = false)
    {
        var caption = Text(label, "control"); caption.ClearValue(TextBlock.ForegroundProperty);
        Control content = caption;
        if (icon != null) content = Row(8, Icon(icon, primary ? "accentInk" : "ink"), caption);
        var b = new Button { Content = content, Foreground = Brush(primary ? "accentInk" : "ink"),
            Background = Brush(primary ? "accent" : flat ? "bg" : "surface"),
            BorderBrush = Brush(primary ? "accent" : "line"), BorderThickness = new Thickness(flat ? 0 : 1),
            HorizontalContentAlignment = HorizontalAlignment.Center };
        AutomationProperties.SetName(b, label);
        // Override the actual Fluent12 state resources, including presenter
        // foreground: primary hover must not become grey with white text.
        foreach(var state in new[]{"PointerOver","Pressed"})
        {
            var fill=primary?Brush(state=="PointerOver"?"accentHover":"accentPressed"):Brush(state=="PointerOver"?"hover":"selected");
            b.Resources["ButtonBackground"+state]=fill;
            b.Resources["ButtonForeground"+state]=b.Foreground;
            b.Resources["ButtonBorderBrush"+state]=primary?fill:Brush("muted");
        }
        b.Resources["ButtonBackgroundDisabled"]=b.Background;
        b.Resources["ButtonForegroundDisabled"]=b.Foreground;
        b.Resources["ButtonBorderBrushDisabled"]=b.BorderBrush;
        WindowDecorationProperties.SetElementRole(b, WindowDecorationsElementRole.User);
        b.Click += (_, _) => action(); return b;
    }
    public static Button IconButton(string label, string icon, Action action)
    {
        var b = Button(label, action, flat: true); b.Content = Icon(icon); b.Width = 32; b.Padding = new Thickness(0); ToolTip.SetTip(b,label); return b;
    }
    // Fluent's disabled template substitutes flat/primary fills. A modal already
    // supplies one scrim: keep the blocked background's normal semantic palette.
    public static List<ContentPresenter> HoldModalColors(params Control[] underlays)
    {
        var held=new List<ContentPresenter>();
        foreach(var button in underlays.SelectMany(c=>c.GetVisualDescendants().OfType<Button>()))
        {
            var p=button.GetVisualDescendants().OfType<ContentPresenter>().FirstOrDefault(c=>c.Name=="PART_ContentPresenter");
            if(p==null)continue;
            p.Background=button.Background;p.Foreground=button.Foreground;p.BorderBrush=button.BorderBrush;
            held.Add(p);
        }
        return held;
    }
    public static void ReleaseModalColors(IEnumerable<ContentPresenter> held)
    {
        foreach(var p in held){p.ClearValue(ContentPresenter.BackgroundProperty);p.ClearValue(ContentPresenter.ForegroundProperty);p.ClearValue(ContentPresenter.BorderBrushProperty);}
    }
    public static StackPanel Column(double gap, params Control[] children)
    { var p = new StackPanel { Spacing = gap }; foreach (var c in children) p.Children.Add(c); return p; }
    public static StackPanel Row(double gap, params Control[] children)
    { var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = gap, VerticalAlignment = VerticalAlignment.Center }; foreach (var c in children) p.Children.Add(c); return p; }
    public static Grid Grid(string cols, params Control[] children)
    { var g = new Grid { ColumnDefinitions = new ColumnDefinitions(cols) }; for (var i = 0; i < children.Length; i++) { Avalonia.Controls.Grid.SetColumn(children[i], i); g.Children.Add(children[i]); } return g; }
    public static Border Panel(Control child, string bg = "surface", Thickness? padding = null, Thickness? border = null) => new()
    { Child = child, Background = Brush(bg), Padding = padding ?? new Thickness(16), BorderBrush = Brush("line"), BorderThickness = border ?? new Thickness(0) };
    public static ScrollViewer Scroll(Control child) => new() { Content = new Border { Child=child, Padding=new Thickness(0,0,12,0) },
        AllowAutoHide=false, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
    public static Slider CompactSlider()
    {
        var slider=new Slider{Height=32,MinHeight=0,Padding=new Thickness(0),VerticalAlignment=VerticalAlignment.Center};
        // Fluent12 uses 15dip rows above and below its 20dip thumb.
        // Reserve 6+20+6 instead so the track shares the buttons' center line.
        slider.Resources["SliderPreContentMargin"]=new GridLength(6);
        slider.Resources["SliderPostContentMargin"]=new GridLength(6);
        return slider;
    }
    public static Image Picture(string key, double height, double width = double.NaN)
    {
        if (!images.TryGetValue(key, out var bitmap)) images[key] = bitmap = new Bitmap(AssetLoader.Open(new Uri($"avares://MediaHub.NativeE/Assets/{key}.webp")));
        return new Image { Source = bitmap, Height = height, Width = width, Stretch = Stretch.UniformToFill, ClipToBounds = true };
    }
    public static Control Icon(string key, string color = "ink", double size = 16)
    {
        var svg = XDocument.Load(AssetLoader.Open(new Uri($"avares://MediaHub.NativeE/Assets/icons/{key}.svg")));
        var group = new DrawingGroup();
        double N(XElement e, string n) => double.Parse(e.Attribute(n)?.Value ?? "0", CultureInfo.InvariantCulture);
        foreach (var e in svg.Root!.Elements())
        {
            if (e.Attribute("stroke")?.Value == "none") continue;
            Geometry? geo = e.Name.LocalName switch {
                "path" => Geometry.Parse(e.Attribute("d")!.Value),
                "circle" => new EllipseGeometry(new Rect(N(e,"cx")-N(e,"r"), N(e,"cy")-N(e,"r"), N(e,"r")*2, N(e,"r")*2)),
                "rect" => new RectangleGeometry(new Rect(N(e,"x"),N(e,"y"),N(e,"width"),N(e,"height"))),
                "line" => new LineGeometry(new Point(N(e,"x1"),N(e,"y1")),new Point(N(e,"x2"),N(e,"y2"))), _ => null };
            if (geo != null) group.Children.Add(new GeometryDrawing { Geometry = geo, Pen = new Pen(Brush(color),2) { LineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round } });
        }
        return new Image { Source = new DrawingImage(group), Width = size, Height = size, IsHitTestVisible = false };
    }
}
