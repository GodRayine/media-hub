using Avalonia.Threading;
namespace MediaHub.Desktop;

public sealed partial class ShellWindow {
    int themeWrites;
    void ChangeTheme(bool dark){
        AppTheme.Apply(dark);ScheduleSave();BuildShell();if(peers==null)return;themeWrites++;
        _=GuardAsync(async()=>{try{await peers.PublishThemeAsync(dark);}finally{themeWrites--;}});
    }
    void PeerChanged()=>Dispatcher.UIThread.Post(()=>_ =GuardAsync(ApplyPeerThemeAsync));
    async Task ApplyPeerThemeAsync(){
        if(peers==null||shuttingDown||themeWrites>0||overlay!=null)return;
        var theme=await peers.ThemeAsync();if(theme is not ("dark" or "light")||themeWrites>0||overlay!=null||shuttingDown)return;
        bool dark=theme=="dark";if(dark==AppTheme.Dark)return;AppTheme.Apply(dark);ScheduleSave();BuildShell();
    }
}
