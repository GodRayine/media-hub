namespace MediaHub.Extensibility;

// Trusted code API1: no Avalonia types, XAML, HTML or executable strings.
// Delegates are NOT the future untrusted/portable JSON view format.
public enum ViewKind { Column, Row, Grid, Text, Image, Button, Input, Select, Check, Progress, Rule, Frame, ActionSlot, Slider, Browser, WebBrowser, MediaCover, LocalPlayer, Workspace, Catalog, MediaCard, Tree, DocumentReader }
public sealed record ViewNode(ViewKind Kind) {
    public string Text { get; init; } = "";
    public string Role { get; init; } = "body";
    public string Icon { get; init; } = "";
    public Action? Activate { get; init; }
    public string Style { get; init; } = "";
    public string Value { get; init; } = "";
    public double Number { get; init; }
    public int Columns { get; init; } = 1;
    public bool Enabled { get; init; } = true;
    public string[] Options { get; init; } = [];
    public IReadOnlyDictionary<string,string> Arguments { get; init; } = new Dictionary<string,string>();
    public IReadOnlyList<ViewNode> Children { get; init; } = [];
    public Action? Click { get; init; }
    public Action<string>? Change { get; init; }
}
public static class V {
    public static ViewNode Column(params ViewNode[] children) => new(ViewKind.Column) { Children = children };
    public static ViewNode Row(params ViewNode[] children) => new(ViewKind.Row) { Children = children };
    public static ViewNode Grid(int columns, params ViewNode[] children) => new(ViewKind.Grid) { Columns=columns, Children=children };
    public static ViewNode Text(string text, string role="body") => new(ViewKind.Text) { Text=text, Role=role };
    public static ViewNode Image(string key, string alt, double height=240) => new(ViewKind.Image) { Value=key, Text=alt, Number=height };
    public static ViewNode Button(string text, Action click, string style="secondary", bool enabled=true) => new(ViewKind.Button) { Text=text, Click=click, Style=style, Enabled=enabled };
    public static ViewNode Input(string label, string value, Action<string> change) => new(ViewKind.Input) { Text=label, Value=value, Change=change };
    public static ViewNode LocalPlayer(Guid video) => new(ViewKind.LocalPlayer) { Value=video.ToString() };
    public static ViewNode DocumentReader(Guid document)=>new(ViewKind.DocumentReader){Value=document.ToString()};
    public static ViewNode MediaCover(string key,string alt) => new(ViewKind.MediaCover) { Value=key,Text=alt };
    public static ViewNode Select(string label, string[] options, string value, Action<string> change) => new(ViewKind.Select) { Text=label, Options=options, Value=value, Change=change };
    public static ViewNode Check(string label, bool value, Action<bool> change) => new(ViewKind.Check) { Text=label, Value=value.ToString(), Change=s=>change(bool.Parse(s)) };
    public static ViewNode Progress(double value, string label) => new(ViewKind.Progress) { Number=value, Text=label };
    public static ViewNode Slider(string label,double value,Action<double> change)=>new(ViewKind.Slider){Text=label,Number=value,Change=s=>change(double.Parse(s,System.Globalization.CultureInfo.InvariantCulture))};
    public static ViewNode Frame(params ViewNode[] children) => new(ViewKind.Frame) { Children=children };
    // Legacy source-bound primitive retained for binary compatibility; no built-in source grants.
    public static ViewNode WebBrowser(string address,Action<string> download)=>new(ViewKind.WebBrowser){Value=address,Change=download};
    public static ViewNode Browser(string source,Action<string> download)=>new(ViewKind.Browser){Value=source,Change=download};
    public static ViewNode Actions(string slot, IReadOnlyDictionary<string,string> args, string fallback="Функция недоступна: расширение отключено") => new(ViewKind.ActionSlot) { Value=slot, Arguments=args, Text=fallback };
}
