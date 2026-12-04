using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace MediaHub.NativeE;

sealed partial class PrototypeWindow
{
    bool playerFullscreen;
    WindowState previousWindowState;
    double volumeValue=75;
    readonly Dictionary<string,double> positions=new();
    double CurrentPosition(Film f)=>positions.GetValueOrDefault(f.File,f.Position);
    bool Completed(Film f)=>f.Watched||CurrentPosition(f)>=100;
    Slider? activeSeek;
    static string PositionTime(Film f,double? position=null)
    { var full=TimeSpan.ParseExact(f.Duration,@"mm\:ss",null);var seconds=(int)Math.Floor(full.TotalSeconds*(position??f.Position)/100+0.000001);return $"{seconds/60:00}:{seconds%60:00}"; }
    static string RemainingTime(Film f)=>PositionTime(f,100-f.Position);
    Slider Seek(TextBlock time)
    {
        var seek=Kit.CompactSlider();seek.Minimum=0;seek.Maximum=100;seek.Value=positions.GetValueOrDefault(selected.File,selected.Position);activeSeek=seek;
        AutomationProperties.SetName(seek,"Позиция просмотра в прототипе");time.Text=PositionTime(selected,seek.Value);
        var film=selected;seek.ValueChanged+=(_,_)=>{positions[film.File]=seek.Value;if(seek.Value>=100)film.Watched=true;time.Text=PositionTime(film,seek.Value);};return seek;
    }
    Button PlayerButton(string label,string icon,Action action)
    {
        var b=Kit.IconButton(label,icon,action);b.Content=Kit.Icon(icon,"playerInk",18);b.Background=Brushes.Transparent;b.Foreground=Kit.Brush("playerInk");
        foreach(var state in new[]{"PointerOver","Pressed"}){b.Resources["ButtonBackground"+state]=Kit.Brush("playerHover");b.Resources["ButtonForeground"+state]=Kit.Brush("playerInk");}
        return b;
    }
    Control Volume()
    {
        var value=Kit.CompactSlider();value.Minimum=0;value.Maximum=100;value.Value=volumeValue;value.Width=72;value.Name="VolumeSlider";
        AutomationProperties.SetName(value,"Громкость в прототипе");value.ValueChanged+=(_,_)=>volumeValue=value.Value;
        var mute=PlayerButton("Выключить или включить звук","volume",()=>{value.Value=value.Value>0?0:75;});
        value.IsEnabled=false;value.Foreground=Kit.Brush("playerInk");value.Background=Kit.Brush("playerHover");value.Resources["SliderThumbBackground"]=Kit.Brush("playerInk");
        var reveal=new Border{Child=value,Width=84,Opacity=0,ClipToBounds=true,IsHitTestVisible=false,Background=Brushes.Transparent};Motion.HoverRegion(reveal);
        var group=Kit.Grid("32,84",mute,reveal);group.Name="VolumeHoverRegion";group.Background=Brushes.Transparent;group.VerticalAlignment=VerticalAlignment.Center;
        value.Margin=new Thickness(6,0,0,0);
        void Reveal(bool show){reveal.Opacity=show?1:0;value.IsEnabled=show;reveal.IsHitTestVisible=show;}
        mute.PointerEntered+=(_,_)=>Reveal(true);
        group.PointerExited+=(_,_)=>{if(!group.IsPointerOver)Reveal(false);};
        mute.GotFocus+=(_,_)=>Reveal(true);value.GotFocus+=(_,_)=>Reveal(true);
        group.LostFocus+=(_,_)=>{if(!group.IsPointerOver&&!group.IsKeyboardFocusWithin)Reveal(false);};
        return group;
    }
    Control PlaybackButtons()
    {
        Button B(string label,string icon,Action action)=>PlayerButton(label,icon,action);
        var play=B(playing?"Пауза":"Продолжить",playing?"player-pause":"player-play",()=>{
            playing=!playing;RenderPlayer();
        });
        var previous=B("Предыдущее видео","player-track-prev",()=>Step(-1));var next=B("Следующее видео","player-track-next",()=>Step(1));
        previous.IsEnabled=next.IsEnabled=DirectoryFilms().Length>1;
        return Kit.Row(2,previous,play,next,
            B("Назад на 10 секунд","rewind-backward-10",()=>SeekBy(-10)),B("Вперёд на 30 секунд","rewind-forward-30",()=>SeekBy(30)));
    }
    void RenderPlayer()
    {
        var title=Kit.Text(selected.Name,"section");title.Margin=new Thickness(12,0,12,0);
        title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;ToolTip.SetTip(title,selected.Name);
        var header=Kit.Panel(Kit.Grid("Auto,*,32",Kit.Button("Медиатека",()=>Navigate("library"),"arrow-left",flat:true),title,PlayerFilesButton()),"bg",new Thickness(12,6));header.IsVisible=!playerFullscreen;
        var picture=Kit.Picture(selected.Image,720,1280);picture.Stretch=Stretch.UniformToFill;
        var frame=new Viewbox{Child=new Border{Child=picture,Width=1280,Height=720,ClipToBounds=true},Stretch=Stretch.Uniform};
        var viewport=new Border{Background=Brushes.Black,Child=frame,ClipToBounds=true,Name="PlayerViewport"};
        var elapsed=Kit.Text("","caption","playerInk");elapsed.Name="TransportElapsed";
        var seek=Seek(elapsed);seek.Margin=new Thickness(0,0,0,2);
        var time=Kit.Row(8,elapsed,Kit.Text("/","caption","playerMuted"),Kit.Text(selected.Duration,"caption","playerInk"));
        var gear=PlayerButton("Настройки плеера","settings",()=>ShowPlayerMenu());gear.Name="PlayerSettings";playerMenuOpener=gear;
        var fullscreen=PlayerButton(playerFullscreen?"Выйти из полноэкранного режима":"Полноэкранный режим",playerFullscreen?"minimize":"maximize",TogglePlayerFullscreen);
        var left=Kit.Column(12,PlaybackButtons(),Kit.Row(12,Volume(),time));left.Orientation=Orientation.Horizontal;
        var right=Kit.Row(8,gear,fullscreen);
        var actions=Kit.Grid("Auto,*,Auto",left,new Border(),right);
        actions.SizeChanged+=(_,e)=>{var narrow=e.NewSize.Width<480;left.Orientation=narrow?Orientation.Vertical:Orientation.Horizontal;left.Spacing=narrow?2:12;right.VerticalAlignment=narrow?VerticalAlignment.Bottom:VerticalAlignment.Center;};
        var controls=Kit.Panel(Kit.Column(2,seek,actions),"playerSurface",new Thickness(16,2,16,8));controls.VerticalAlignment=VerticalAlignment.Bottom;controls.Name="PlayerControls";
        var video=new Grid{ClipToBounds=true};video.Children.Add(viewport);video.Children.Add(controls);
        if(playerFullscreen)
        {
            var files=PlayerFilesButton(fullscreen:true);files.HorizontalAlignment=HorizontalAlignment.Right;files.VerticalAlignment=VerticalAlignment.Top;files.Margin=new Thickness(12);
            video.Children.Add(files);
        }
        var p=new Grid{RowDefinitions=new RowDefinitions("Auto,*"),ClipToBounds=true};p.Children.Add(header);
        Grid.SetRow(video,1);p.Children.Add(video);
        playerMenuLayer=new Grid{IsVisible=false,Background=Brushes.Transparent,ZIndex=10,Name="PlayerMenuLayer"};Grid.SetRowSpan(playerMenuLayer,2);
        playerMenuLayer.PointerPressed+=(_,e)=>{if(ReferenceEquals(e.Source,playerMenuLayer)){HidePlayerMenu();e.Handled=true;}};
        p.Children.Add(playerMenuLayer);center.Content=p;
    }
    void TogglePlayerFullscreen()
    {
        HidePlayerMenu();
        if(!playerFullscreen){previousWindowState=WindowState;playerFullscreen=true;WindowState=WindowState.FullScreen;}
        else{playerFullscreen=false;WindowState=previousWindowState;}
        RenderPlayer();Adapt();
    }
    void Step(int direction)
    { var films=DirectoryFilms();if(films.Length<2)return;var i=Array.IndexOf(films,selected);OpenPlayerFile(films[(i+direction+films.Length)%films.Length]); }
    void SeekBy(int seconds)
    {
        if(activeSeek==null)return;
        var duration=TimeSpan.ParseExact(selected.Duration,@"mm\:ss",null).TotalSeconds;
        activeSeek.Value=Math.Clamp(activeSeek.Value+seconds/duration*100,0,100);
    }
}
