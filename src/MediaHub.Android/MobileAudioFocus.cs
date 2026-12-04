using Android.Content;
using Android.Media;
namespace MediaHub.Android;

sealed class MobileAudioFocus:Java.Lang.Object,AudioManager.IOnAudioFocusChangeListener {
    readonly AudioManager manager=(AudioManager)global::Android.App.Application.Context.GetSystemService(Context.AudioService)!;
    readonly Action lost;readonly AudioFocusRequestClass request;readonly NoisyReceiver noisy;
    bool registered,held;
    sealed class NoisyReceiver(Action lost):BroadcastReceiver {public override void OnReceive(Context? context,Intent? intent){if(intent?.Action==AudioManager.ActionAudioBecomingNoisy)lost();}}
    internal MobileAudioFocus(Action lost){
        this.lost=lost;noisy=new(lost);
        using var attributes=new AudioAttributes.Builder().SetUsage(AudioUsageKind.Media)!.SetContentType(AudioContentType.Movie)!.Build()!;
        request=new AudioFocusRequestClass.Builder(AudioFocus.Gain).SetAudioAttributes(attributes)!.SetOnAudioFocusChangeListener(this)!.SetWillPauseWhenDucked(true)!.Build()!;
    }
    internal bool Acquire(){
        if(held)return true;held=manager.RequestAudioFocus(request)==AudioFocusRequest.Granted;
        if(held&&!registered){using var filter=new IntentFilter(AudioManager.ActionAudioBecomingNoisy);if(OperatingSystem.IsAndroidVersionAtLeast(33))global::Android.App.Application.Context.RegisterReceiver(noisy,filter,ReceiverFlags.NotExported);else global::Android.App.Application.Context.RegisterReceiver(noisy,filter);registered=true;}return held;
    }
    public void OnAudioFocusChange(AudioFocus focusChange){if(focusChange is AudioFocus.Loss or AudioFocus.LossTransient or AudioFocus.LossTransientCanDuck){held=false;lost();}}
    internal void Release(){manager.AbandonAudioFocusRequest(request);held=false;}
    protected override void Dispose(bool disposing){if(disposing){Release();if(registered){global::Android.App.Application.Context.UnregisterReceiver(noisy);registered=false;}noisy.Dispose();request.Dispose();manager.Dispose();}base.Dispose(disposing);}
}
