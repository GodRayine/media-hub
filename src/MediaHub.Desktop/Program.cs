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
            if(args.Length==1&&args[0]==MediaHub.Hosting.ScriptProcess.WorkerArgument)return MediaHub.Hosting.ScriptProcess.RunWorkerAsync().GetAwaiter().GetResult();
            if(args.FirstOrDefault()=="--extensions")return ExtensionCommand.RunAsync(args).GetAwaiter().GetResult();
            if(args.FirstOrDefault()=="--profile-recovery")return ProfileCommand.Run(args);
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
            try{
                var shell=new ShellWindow();lifetime.MainWindow=shell;
                if(OperatingSystem.IsLinux()){
                    var signals=new[]{System.Runtime.InteropServices.PosixSignal.SIGTERM,System.Runtime.InteropServices.PosixSignal.SIGINT}
                        .Select(signal=>System.Runtime.InteropServices.PosixSignalRegistration.Create(signal,context=>{
                            context.Cancel=true;Avalonia.Threading.Dispatcher.UIThread.Post(()=>_ =shell.ShutdownAsync());
                        })).ToArray();
                    lifetime.Exit+=(_,_)=>{foreach(var signal in signals)signal.Dispose();};
                }
            }
            catch(Exception error)when(error is not OutOfMemoryException){
                var failure=new Avalonia.Controls.Window{Title="Media Hub — профиль не открыт",Width=560,Height=340};
                failure.Content=new Avalonia.Controls.Border{Padding=new Thickness(24),Child=Ui.Column(20,
                    Ui.Text("Не удалось открыть профиль","h2"),Ui.Text(error is MediaHub.Infrastructure.ProfileRestorePendingException pending?pending.Message:"Данные сохранены без удаления. Закройте другую копию Media Hub или проверьте доступ к папке профиля. Для отдельного профиля используйте параметр --profile."),Ui.Text("Код: "+error.GetType().Name,"label"),Ui.Button("Закрыть",failure.Close))};
                failure.Closed+=(_,_)=>lifetime.Shutdown(2);lifetime.MainWindow=failure;
            }
        }
        base.OnFrameworkInitializationCompleted();
    }
}
