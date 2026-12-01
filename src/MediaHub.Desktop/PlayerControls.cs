using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using LibVLCSharp.Shared;
using LibVLCSharp.Shared.Structures;
using MediaHub.Application.Contracts;
namespace MediaHub.Desktop;

internal sealed partial class LocalPlayer {
    sealed record Track(int Id,string Name){public override string ToString()=>Name;}
    readonly ComboBox audio=Choice("Аудиодорожка"),subtitles=Choice("Дорожка субтитров"),rate=Choice("Скорость воспроизведения");
    readonly CheckBox autoNext=Ui.Check("Включать следующую серию автоматически");
    readonly Button watchedButton=Ui.Button("Отметить просмотренным",()=>{});
    Button? nextButton;Control? advancedControls;LibraryVideo? nextVideo;Action<Guid>? openNext;
    bool syncing,infoLoaded;int audioDelay,subtitleDelay;readonly TextBlock delays=Ui.Text("Аудио: 0 мс · субтитры: 0 мс","metric");
    internal bool Fullscreen {get;private set;}
    static ComboBox Choice(string name){var c=new ComboBox{MinHeight=44,MinWidth=160,HorizontalAlignment=Avalonia.Layout.HorizontalAlignment.Stretch,FontSize=Typography.Size("input")};AutomationProperties.SetName(c,name);return c;}
    Control Advanced(Action<Guid> next,Action fullscreen,Func<Task<string?>> subtitle){
        openNext=next;nextButton=Ui.Button("Следующая серия",GoNext);nextButton.IsEnabled=false;
        watchedButton.IsEnabled=false;
        watchedButton.Click+=(_,_)=>Run(async()=>{await commands.WaitAsync(lifetime.Token);try{if(file==null||duration<=0)return;watched=!watched;ended=false;await SaveAsync();}finally{commands.Release();}});
        audio.SelectionChanged+=(_,_)=>{if(!syncing&&audio.SelectedItem is Track t){int id=t.Id;Run(()=>ChangeAsync(p=>p.SetAudioTrack(id)));}};
        subtitles.SelectionChanged+=(_,_)=>{if(!syncing&&subtitles.SelectedItem is Track t){int id=t.Id;Run(()=>ChangeAsync(p=>p.SetSpu(id)));}};
        rate.ItemsSource=new[]{"0,5×","0,75×","1×","1,25×","1,5×","2×"};rate.SelectedIndex=2;
        rate.SelectionChanged+=(_,_)=>{if(!syncing){float speed=new[]{.5f,.75f,1f,1.25f,1.5f,2f}[Math.Clamp(rate.SelectedIndex,0,5)];Run(()=>ChangeAsync(p=>p.SetRate(speed)==0));}};
        audio.IsEnabled=subtitles.IsEnabled=rate.IsEnabled=false;
        var add=Ui.Button("Добавить субтитры",()=>_ =AddSubtitleAsync(subtitle));
        var settings=Ui.Column(12,Ui.Text("Дорожки и синхронизация","section"),Ui.Row(Ui.Column(4,Ui.Text("Аудио","label"),audio),Ui.Column(4,Ui.Text("Субтитры","label"),subtitles),Ui.Column(4,Ui.Text("Скорость","label"),rate)),add,
            delays,Ui.Row(Ui.Button("Аудио −50 мс",()=>Delay(false,-50)),Ui.Button("Аудио +50 мс",()=>Delay(false,50)),Ui.Button("Субтитры −50 мс",()=>Delay(true,-50)),Ui.Button("Субтитры +50 мс",()=>Delay(true,50)),Ui.Button("Сбросить задержки",()=>{audioDelay=subtitleDelay=0;ApplyDelays();})),
            Ui.Text("Положительная задержка сдвигает дорожку позже. Задержки и скорость действуют до смены видео.","muted"));
        settings.IsVisible=false;advancedControls=settings;
        return Ui.Column(12,Ui.Row(nextButton,watchedButton,Ui.Button("Во весь экран",fullscreen),Ui.Button("Дорожки и настройки",()=>{settings.IsVisible=!settings.IsVisible;})),autoNext,settings);
    }
    internal void FullscreenChanged(bool value){Fullscreen=value;playerHeader.IsVisible=!value;if(value&&advancedControls!=null)advancedControls.IsVisible=false;}
    void SetNext(LibraryVideo? next){nextVideo=next;if(nextButton!=null){nextButton.IsEnabled=next!=null;ToolTip.SetTip(nextButton,next==null?"Следующая доступная серия не найдена в этом каталоге.":next.FileName);}autoNext.IsEnabled=next!=null;}
    void GoNext(){if(Current&&nextVideo!=null)openNext?.Invoke(nextVideo.Id);}
    async Task ChangeAsync(Func<MediaPlayer,bool> change){await commands.WaitAsync(lifetime.Token);try{if(player==null||duration<=0)return;if(!await Task.Run(()=>change(player),lifetime.Token))await ErrorAsync("Движок не поддерживает выбранную настройку для этого файла.");}finally{commands.Release();}}
    void Delay(bool sub,int delta){if(sub)subtitleDelay=Math.Clamp(subtitleDelay+delta,-10000,10000);else audioDelay=Math.Clamp(audioDelay+delta,-10000,10000);ApplyDelays();}
    void ApplyDelays(){int a=audioDelay,s=subtitleDelay;delays.Text=$"Аудио: {a} мс · субтитры: {s} мс";Run(()=>ChangeAsync(p=>p.SetAudioDelay(a*1000L)&&p.SetSpuDelay(s*1000L)));}
    async Task AddSubtitleAsync(Func<Task<string?>> choose){
        if(busy||disposed)return;var path=await choose();if(path==null||disposed)return;
        Run(()=>ChangeAsync(p=>p.AddSlave(MediaSlaveType.Subtitle,new Uri(path).AbsoluteUri,true)));
    }
    async Task UpdateAdvancedAsync(){
        var tracks=await Task.Run(()=> (Audio:player!.AudioTrackDescription,Subtitles:player.SpuDescription,AudioId:player.AudioTrack,SubtitleId:player.Spu,Rate:player.Rate),lifetime.Token);
        syncing=true;try{
            Update(audio,tracks.Audio,tracks.AudioId);Update(subtitles,tracks.Subtitles,tracks.SubtitleId);rate.IsEnabled=true;
            float[] speeds=[.5f,.75f,1,1.25f,1.5f,2];rate.SelectedIndex=Array.FindIndex(speeds,s=>Math.Abs(s-tracks.Rate)<.01f);
        }finally{syncing=false;}
    }
    static void Update(ComboBox combo,TrackDescription[] descriptions,int selected){
        var tracks=descriptions.Select(d=>new Track(d.Id,d.Id==-1?"Отключено":d.Name)).ToArray();
        if(!(combo.ItemsSource is Track[] old)||!old.SequenceEqual(tracks))combo.ItemsSource=tracks;
        combo.SelectedItem=(combo.ItemsSource as Track[])?.FirstOrDefault(t=>t.Id==selected);combo.IsEnabled=tracks.Length>0;
    }
    internal bool HandlePlaybackKey(Key key,KeyModifiers modifiers,object? focused){
        if(modifiers!=KeyModifiers.None||focused is TextBox or ComboBox or Slider||!Current)return false;
        if(key is Key.Space&&focused is Button or CheckBox)return false;
        switch(key){case Key.Space:case Key.K:Run(ToggleAsync);break;case Key.Left:Run(()=>SeekAsync(lastPosition-10000));break;case Key.Right:Run(()=>SeekAsync(lastPosition+10000));break;case Key.M:if(desiredVolume>0){unmutedVolume=desiredVolume;volume.Value=0;}else volume.Value=unmutedVolume;break;default:return false;}return true;
    }
    internal void StartExplicit()=>Run(ToggleAsync);
}
