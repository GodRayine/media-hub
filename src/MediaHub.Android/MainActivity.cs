using Android.App;
using Android.Content.PM;
using Android.Runtime;
using Avalonia.Android;
using Avalonia.Threading;
namespace MediaHub.Android;

[Activity(Name="ru.gordry.mediahub.MainActivity",Label="Media Hub",MainLauncher=true,Exported=true,Theme="@style/Theme.AppCompat.DayNight.NoActionBar",
 ConfigurationChanges=ConfigChanges.Orientation|ConfigChanges.ScreenSize|ConfigChanges.UiMode|ConfigChanges.KeyboardHidden)]
public sealed class MainActivity : AvaloniaMainActivity {
    bool popupBackKey;
    internal static bool Foreground {get;private set;}
    protected override void OnCreate(global::Android.OS.Bundle? savedInstanceState){base.OnCreate(savedInstanceState);VolumeControlStream=global::Android.Media.Stream.Music;BackRequested+=(_,e)=>{if(popupBackKey||!e.Handled&&MobileView.Active?.Back()==true)e.Handled=true;};}
    protected override void OnResume(){base.OnResume();Foreground=true;AndroidDownloadExecution.Schedule();AndroidPeerExecution.Visibility(true);}
    public override bool DispatchKeyEvent(global::Android.Views.KeyEvent? e){
        // Avalonia maps hardware Back to Escape on key-down. Consume the pair
        // here when closing a popup. API36 may also invoke BackRequested before
        // key-up, so that callback must respect the same consumed-pair flag.
        if(e?.KeyCode==global::Android.Views.Keycode.Back){
            if(e.Action==global::Android.Views.KeyEventActions.Down&&e.RepeatCount==0)popupBackKey=MobileView.Active?.DismissPopup()==true;
            if(popupBackKey){if(e.Action==global::Android.Views.KeyEventActions.Up)popupBackKey=false;return true;}
        }
        return base.DispatchKeyEvent(e);
    }
    protected override void OnPause(){popupBackKey=false;Foreground=false;AndroidPeerExecution.Visibility(false);Dispatcher.UIThread.Post(()=>_ =MobileView.Active?.SaveAsync());base.OnPause();}
}

[Application]
public sealed class AndroidApp : AvaloniaAndroidApplication<MobileApp> {
    public AndroidApp(IntPtr reference,JniHandleOwnership ownership):base(reference,ownership){}
}
