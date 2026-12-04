using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using System.Text.Json;
namespace MediaHub.Desktop;

static class AppTheme {
    public static bool Dark { get; private set; }
    public static void Apply(bool dark) {
        Dark=dark;var app=Avalonia.Application.Current!;app.RequestedThemeVariant=dark?ThemeVariant.Dark:ThemeVariant.Light;
        app.Resources["ui-font"]=Typography.Family("body");
        using var json=JsonDocument.Parse(File.ReadAllText(Path.Combine(Ui.AssetDirectory,"design-tokens.json")));
        var theme=json.RootElement.GetProperty("themes").GetProperty(dark?"dark":"light");
        foreach(var role in theme.EnumerateObject())app.Resources[role.Name]=new SolidColorBrush(Color.Parse(role.Value.GetString()!));
        if(app.Styles.OfType<FluentTheme>().FirstOrDefault() is {} fluent)
            fluent.Palettes[dark?ThemeVariant.Dark:ThemeVariant.Light]=new ColorPaletteResources { Accent=Color.Parse(theme.GetProperty("accent").GetString()!) };
    }
    public static IBrush Brush(string key)=>(IBrush)Avalonia.Application.Current!.Resources[key]!;
}
