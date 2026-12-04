using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;

namespace MediaHub.NativeE;

sealed class App : Application
{
    public override void Initialize() { Styles.Add(new FluentTheme()); Kit.Install(this); }
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new PrototypeWindow();
        base.OnFrameworkInitializationCompleted();
    }
    [STAThread] public static void Main(string[] args) =>
        AppBuilder.Configure<App>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
}
