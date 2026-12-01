using Avalonia.Controls;
using Avalonia.Platform;
using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
namespace MediaHub.Desktop;
public sealed partial class ShellWindow {
    internal Control Browser(IExtensionContext context,ViewNode node){
        if(node.Value!="aniliberty"||context is not IScopedExtensionContext scoped||!scoped.Scope.Allows(new(Right.SourceBrowser,"aniliberty")))return Ui.Text("Нет доступа к браузеру источника.","error");
        if(options.ManagedLifetime&&!servicesReady)return Ui.Text("Подготавливаем браузер…","status");
        if(!options.ManagedLifetime)return Ui.Box(Ui.Text("Native WebView: AniLiberty. Проверяется отдельно на Windows.","muted"));
        if(!OperatingSystem.IsWindows())return Ui.Text("Браузер этой сборки проверяется на Windows. Для поиска используйте API AniLiberty.","muted");
        if(!browserOpened)return Ui.Column(12,Ui.Text("Сайт открывается по вашему действию.","muted"),Ui.Button("Открыть сайт AniLiberty",()=>{browserOpened=true;RenderPage();},"primary"));
        var web=new NativeWebView{Height=600,AdapterPreference=[WebViewAdapterType.WebView2]};var status=Ui.Text("Открываем браузер AniLiberty…","status");WindowsBrowserPolicy? policy=null;string? pendingTorrent=null;DateTimeOffset pendingAt=default;
        void Handoff(string address){if(address.StartsWith("blob:",StringComparison.Ordinal)){if(pendingTorrent==null||DateTimeOffset.UtcNow-pendingAt>TimeSpan.FromSeconds(30)){status.Text="Временная ссылка сайта недоступна. Выберите торрент через поиск AniLiberty.";return;}address=pendingTorrent;}if(Uri.TryCreate(address,UriKind.Absolute,out var uri)&&(uri.Scheme=="https"||uri.Scheme=="magnet")&&uri.UserInfo.Length==0&&(context is ISourceExtensionContext bridge))bridge.Post(()=>node.Change?.Invoke(address));}
        bool Allowed(Uri? uri)=>uri?.Scheme=="https"&&uri.Port==443&&uri.UserInfo.Length==0&&(uri.Host=="aniliberty.top"||uri.Host.EndsWith(".aniliberty.top",StringComparison.Ordinal));
        bool Candidate(Uri uri)=>uri.Scheme=="magnet"||uri.AbsolutePath.EndsWith(".torrent",StringComparison.OrdinalIgnoreCase)||uri.AbsolutePath.Contains("/anime/torrents/")&&uri.AbsolutePath.EndsWith("/file");
        web.EnvironmentRequested+=(_,e)=>{if(e is WindowsWebView2EnvironmentRequestedEventArgs env){env.UserDataFolder=Path.Combine(options.ProfileRoot,"browser","aniliberty");env.ProfileName="AniLiberty";env.AllowSingleSignOnUsingOSPrimaryAccount=false;env.ExperimentalOffscreen=false;}};
        web.WebResourceRequested+=(_,e)=>{if(e.Request.Method==HttpMethod.Get&&Allowed(e.Request.Uri)&&Candidate(e.Request.Uri)){pendingTorrent=e.Request.Uri.AbsoluteUri;pendingAt=DateTimeOffset.UtcNow;}};
        web.NavigationStarted+=(_,e)=>{if(e.Request?.AbsoluteUri=="about:blank")return;if(e.Request is {} uri&&Candidate(uri)){e.Cancel=true;Handoff(uri.AbsoluteUri);}else if(!Allowed(e.Request)){e.Cancel=true;status.Text="Переход вне сайта источника заблокирован.";}};
        web.NewWindowRequested+=(_,e)=>{e.Handled=true;if(e.Request is {} uri&&Candidate(uri))Handoff(uri.AbsoluteUri);else if(Allowed(e.Request))web.Source=e.Request!;};
        web.AdapterCreated+=(_,e)=>{try{
            if(e.TryGetPlatformHandle() is not IWindowsWebView2PlatformHandle handle)throw new NotSupportedException();
            if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException();policy=new(handle.CoreWebView2,Handoff);web.Source=new Uri("https://aniliberty.top/");
        }catch(Exception error)when(error is not OutOfMemoryException){web.IsVisible=false;status.Text="Не удалось запустить защищённый браузер. Используйте поиск AniLiberty через API.";_ = ReportErrorAsync("browser.failed",error);}};
        web.AdapterDestroyed+=(_,_)=>{if(OperatingSystem.IsWindows())policy?.Dispose();policy=null;};
        web.NavigationCompleted+=(_,e)=>status.Text=e.IsSuccess?"AniLiberty · скачивание передаётся в экран подтверждения":"Не удалось открыть страницу. Проверьте сеть и повторите открытие браузера.";
        web.ProcessTerminated+=(_,_)=>{web.IsVisible=false;status.Text="Процесс браузера завершился. Откройте браузер заново.";};
        return Ui.Column(12,status,web);
    }
}
