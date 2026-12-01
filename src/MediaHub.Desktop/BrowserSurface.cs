using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform;
using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
namespace MediaHub.Desktop;
public sealed partial class ShellWindow {
    internal Control Browser(IExtensionContext context,ViewNode node){
        if(context is not IScopedExtensionContext scoped||!scoped.Scope.Allows(new(Right.SourceBrowser,"web")))return Ui.Text("Нет доступа к встроенному браузеру.","error");
        var initial=node.Value;
        if(initial.Length>0&&!WebAddress.TryNormalize(initial,out initial))return Ui.Text("Некорректный адрес сайта.","error");
        if(options.ManagedLifetime&&!servicesReady)return Ui.Text("Подготавливаем браузер…","status");
        if(!options.ManagedLifetime||!options.EnableNativeBrowser)return Ui.Box(Ui.Text("Встроенный браузер · "+(initial.Length==0?"новая страница":initial),"muted"));
        if(!OperatingSystem.IsWindows())return Ui.Text("Встроенный браузер этой сборки доступен на Windows.","muted");
        if(!browserOpened)return Ui.Column(12,Ui.Text("Браузер открывается по вашему действию.","muted"),Ui.Button("Открыть браузер",()=>{browserOpened=true;RenderPage();},"primary"));
        var web=new NativeWebView{Height=600,AdapterPreference=[WebViewAdapterType.WebView2]};var status=Ui.Text("Новая страница","status");WindowsBrowserPolicy? policy=null;bool ready=false;
        var location=new TextBox{Text=initial,FontSize=Typography.Size("input")};AutomationProperties.SetName(location,"Адрес страницы");
        void Handoff(string value){
            if(value.StartsWith("blob:",StringComparison.Ordinal)){status.Text="Сайт выдал временную blob-ссылку. Скопируйте исходную ссылку на торрент/файл или magnet в Загрузки.";return;}
            if(Uri.TryCreate(value,UriKind.Absolute,out var uri)&&uri.Scheme is "https" or "magnet"&&uri.UserInfo.Length==0&&context is ISourceExtensionContext bridge)bridge.Post(()=>node.Change?.Invoke(value));
            else status.Text="Для загрузки нужна HTTPS-ссылка или magnet.";
        }
        static bool Allowed(Uri? uri)=>uri!=null&&uri.Scheme is "http" or "https"&&uri.UserInfo.Length==0;
        static bool Candidate(Uri uri)=>uri.Scheme=="magnet"||uri.AbsolutePath.EndsWith(".torrent",StringComparison.OrdinalIgnoreCase);
        var back=Ui.Button("Назад по страницам",()=>{if(ready&&web.CanGoBack)web.GoBack();});var forward=Ui.Button("Вперёд по страницам",()=>{if(ready&&web.CanGoForward)web.GoForward();});back.IsEnabled=false;forward.IsEnabled=false;
        void Navigate(){
            var value=location.Text??"";
            if(value.StartsWith("magnet:",StringComparison.OrdinalIgnoreCase)){Handoff(value);return;}
            if(!WebAddress.TryNormalize(value,out var url)){status.Text="Введите HTTP- или HTTPS-адрес сайта.";return;}
            if(!ready){status.Text="Браузер ещё запускается. Повторите переход через несколько секунд.";return;}
            web.Source=new Uri(url);location.Text=url;
        }
        location.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;Navigate();}};
        web.EnvironmentRequested+=(_,e)=>{if(e is WindowsWebView2EnvironmentRequestedEventArgs env){env.UserDataFolder=Path.Combine(options.ProfileRoot,"browser","web");env.ProfileName="MediaHub";env.AllowSingleSignOnUsingOSPrimaryAccount=false;env.ExperimentalOffscreen=false;}};
        web.NavigationStarted+=(_,e)=>{if(e.Request?.AbsoluteUri=="about:blank")return;if(e.Request is {} uri&&Candidate(uri)){e.Cancel=true;Handoff(uri.AbsoluteUri);}else if(!Allowed(e.Request)){e.Cancel=true;status.Text="Этот тип ссылки не открывается в браузере.";}else status.Text="Открываем страницу…";};
        web.NewWindowRequested+=(_,e)=>{e.Handled=true;if(e.Request is {} uri&&Candidate(uri))Handoff(uri.AbsoluteUri);else if(Allowed(e.Request))web.Source=e.Request!;};
        web.AdapterCreated+=(_,e)=>{try{
            if(e.TryGetPlatformHandle() is not IWindowsWebView2PlatformHandle handle)throw new NotSupportedException();
            if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException();policy=new(handle.CoreWebView2,Handoff);ready=true;if(initial.Length>0)web.Source=new Uri(initial);
        }catch(Exception error)when(error is not OutOfMemoryException){web.IsVisible=false;status.Text="Не удалось запустить браузер. Проверьте наличие WebView2 и повторите открытие.";_ = ReportErrorAsync("browser.failed",error);}};
        web.AdapterDestroyed+=(_,_)=>{ready=false;if(OperatingSystem.IsWindows())policy?.Dispose();policy=null;};
        web.NavigationCompleted+=(_,e)=>{if(Allowed(web.Source))location.Text=web.Source.AbsoluteUri;back.IsEnabled=web.CanGoBack;forward.IsEnabled=web.CanGoForward;status.Text=e.IsSuccess?"Страница открыта · загрузки передаются в экран подтверждения":"Не удалось открыть страницу. Проверьте сеть и повторите переход.";};
        web.ProcessTerminated+=(_,_)=>{ready=false;web.IsVisible=false;status.Text="Процесс браузера завершился. Откройте браузер заново.";};
        return Ui.Column(12,Ui.Text("Адрес страницы","label"),location,Ui.Row(Ui.Button("Перейти",Navigate,"primary"),back,forward,Ui.Button("Обновить страницу",()=>{if(ready)web.Refresh();}),Ui.Button("Остановить страницу",()=>{if(ready)web.Stop();})),status,web);
    }
}
