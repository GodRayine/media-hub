using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using System.Text.Json;
namespace MediaHub.Desktop;

static class Program {
    [STAThread] public static int Main(string[] args){
        try{
            if(args.Length==1&&args[0]=="--resolve-magnet")return MediaHub.Infrastructure.Downloads.MagnetResolver.RunChildAsync().GetAwaiter().GetResult();
            LaunchOptions.Parse(args);
            using var installerLease=OperatingSystem.IsWindows()?new Mutex(false,@"Local\MediaHub.Desktop.Runtime"):null;
            if(LaunchOptions.Smoke)return LaunchOptions.SmokeAsync().GetAwaiter().GetResult();
            return AppBuilder.Configure<MediaHubApp>().UsePlatformDetect().LogToTrace().StartWithClassicDesktopLifetime(args,Avalonia.Controls.ShutdownMode.OnExplicitShutdown);
        }catch(Exception error)when(error is not OutOfMemoryException){Console.Error.WriteLine("Media Hub startup failed: "+error.GetType().Name);if(Environment.GetEnvironmentVariable("MEDIAHUB_STARTUP_TRACE")=="1")Console.Error.WriteLine(error.StackTrace);return 2;}
    }
}
public sealed class MediaHubApp : Avalonia.Application {
    public override void Initialize(){AvaloniaXamlLoader.Load(this);TrayMenuStyles.Install(this);AppTheme.Apply(true);}
    public override void OnFrameworkInitializationCompleted(){
        if(ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime){
            try{lifetime.MainWindow=new ShellWindow();}
            catch(Exception error)when(error is not OutOfMemoryException){
                var failure=new Avalonia.Controls.Window{Title="Media Hub — профиль не открыт",Width=560,Height=340};
                failure.Content=new Avalonia.Controls.Border{Padding=new Thickness(24),Child=Ui.Column(20,
                    Ui.Text("Не удалось открыть профиль","h2"),Ui.Text("Данные сохранены без удаления. Закройте другую копию Media Hub или проверьте доступ к папке профиля. Для отдельного профиля используйте параметр --profile."),Ui.Text("Код: "+error.GetType().Name,"label"),Ui.Button("Закрыть",failure.Close))};
                failure.Closed+=(_,_)=>lifetime.Shutdown(2);lifetime.MainWindow=failure;
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}
static class AppTheme {
    public static bool Dark { get; private set; }
    public static void Apply(bool dark) {
        Dark=dark;var app=Avalonia.Application.Current!;app.RequestedThemeVariant=dark?ThemeVariant.Dark:ThemeVariant.Light;
        using var json=JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"assets/design-tokens.json")));
        var theme=json.RootElement.GetProperty("themes").GetProperty(dark?"dark":"light");
        foreach(var role in theme.EnumerateObject())app.Resources[role.Name]=new SolidColorBrush(Color.Parse(role.Value.GetString()!));
        if(app.Styles.OfType<FluentTheme>().FirstOrDefault() is {} fluent)
            fluent.Palettes[dark?ThemeVariant.Dark:ThemeVariant.Light]=new ColorPaletteResources { Accent=Color.Parse(theme.GetProperty("accent").GetString()!) };
    }
    public static IBrush Brush(string key)=>(IBrush)Avalonia.Application.Current!.Resources[key]!;
}
