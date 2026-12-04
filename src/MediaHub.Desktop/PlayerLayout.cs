using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MediaHub.Application.Contracts;
namespace MediaHub.Desktop;
internal sealed partial class LocalPlayer {
    ContentControl playerFiles=new();Border menu=new();Grid videoLayer=null!;
    Button? filesButton;bool filesOpen;LibraryVideo[] directoryFiles=[];
    Button? fullscreenFilesButton,fullscreenToggle,settingsButton;
    Action? menuBack;
    internal bool FilesOpen{get=>filesOpen;set{if(value!=filesOpen)ToggleFiles();}}
    internal bool ClosePopup(){if(!menu.IsVisible)return false;ClosePlayerMenu();return true;}
    Button PB(string name,string icon,Action click){var b=Ui.IconButton(name,icon,click);b.Content=Ui.Icon(icon,"playerInk");b.Background=Brushes.Transparent;b.Foreground=AppTheme.Brush("playerInk");b.Resources["ButtonBackgroundPointerOver"]=AppTheme.Brush("playerHover");return b;}
    void BuildPlayerLayout(Action back){
        filesButton=Ui.IconButton("Показать файлы текущего каталога","list",ToggleFiles);
        filesButton.IsVisible=remote==null;
        title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;
        var returnButton=Ui.Button(remote==null?"Медиатека":"Устройство",back,"flat");returnButton.Content=Ui.IconLabel("arrow-left",remote==null?"Медиатека":"Устройство");
        ((Border)playerHeader).Child=Ui.Grid("Auto,*,32",returnButton,title,filesButton);((Border)playerHeader).Padding=new Thickness(12,6);
        videoLayer=new Grid{Background=Brushes.Black,ClipToBounds=true};videoLayer.Children.Add((Control?)surface??Ui.Text("Видеоповерхность доступна в Windows-приложении."));
        play.Width=32;play.Padding=new Thickness(0);play.Background=Brushes.Transparent;SetPlayCaption("Воспроизвести");
        var previous=PB("Предыдущее видео","player-track-prev",()=>StepDirectory(-1));var next=PB("Следующее видео","player-track-next",()=>StepDirectory(1));
        previous.IsEnabled=next.IsEnabled=false;
        volume.Width=72;volume.MinHeight=0;volume.Height=32;volume.Resources["SliderPreContentMargin"]=new GridLength(6);volume.Resources["SliderPostContentMargin"]=new GridLength(6);
        var reveal=new Border{Child=volume,Width=84,Opacity=0,IsHitTestVisible=false};Motion.HoverRegion(reveal);
        var mute=PB("Выключить или включить звук","volume",()=>{if(volume.Value>0){unmutedVolume=(int)volume.Value;volume.Value=0;}else volume.Value=unmutedVolume;});
        var volumeGroup=Ui.Inline(0,mute,reveal);volumeGroup.Background=Brushes.Transparent;
        void Reveal(bool show){reveal.Opacity=show?1:0;reveal.IsHitTestVisible=show;volume.IsEnabled=show;}
        mute.PointerEntered+=(_,_)=>Reveal(true);mute.GotFocus+=(_,_)=>Reveal(true);volume.GotFocus+=(_,_)=>Reveal(true);volumeGroup.PointerExited+=(_,_)=>{if(!volumeGroup.IsPointerOver&&!volumeGroup.IsKeyboardFocusWithin)Reveal(false);};volumeGroup.LostFocus+=(_,_)=>{if(!volumeGroup.IsPointerOver&&!volumeGroup.IsKeyboardFocusWithin)Reveal(false);};Reveal(false);
        clock.Foreground=AppTheme.Brush("playerInk");
        var primary=Ui.Inline(2,previous,play,next,PB("Назад на 10 секунд","rewind-backward-10",()=>Run(()=>SeekAsync(lastPosition-10000))),PB("Вперёд на 30 секунд","rewind-forward-30",()=>Run(()=>SeekAsync(lastPosition+30000))));
        var left=Ui.Inline(12,primary,Ui.Inline(8,volumeGroup,clock));
        var right=Ui.Inline(8,settingsButton=PB("Настройки плеера","settings",ShowPlayerMenu),fullscreenToggle=PB("Полноэкранный режим","maximize",toggleFullscreen));
        var actions=Ui.Grid("Auto,*,Auto",left,new Border(),right);actions.SizeChanged+=(_,e)=>{left.Orientation=e.NewSize.Width<480?Orientation.Vertical:Orientation.Horizontal;left.Spacing=e.NewSize.Width<480?2:12;right.VerticalAlignment=VerticalAlignment.Bottom;};
        position.MinHeight=0;position.Height=32;position.Resources["SliderPreContentMargin"]=new GridLength(6);position.Resources["SliderPostContentMargin"]=new GridLength(6);
        var controls=new Border{Child=Ui.Column(0,position,actions),Background=AppTheme.Brush("playerSurface"),Padding=new Thickness(16,0,16,8),VerticalAlignment=VerticalAlignment.Bottom};videoLayer.Children.Add(controls);
        // Controls remain visible: reserve their measured height so decoded
        // subtitles and the bottom of the picture cannot sit underneath them.
        controls.SizeChanged+=(_,e)=>{if(surface!=null)surface.Margin=new Thickness(0,0,0,e.NewSize.Height);};
        menu=new Border{IsVisible=false,Background=AppTheme.Brush("playerMenu"),Padding=new Thickness(12),CornerRadius=new CornerRadius(6),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Bottom,Margin=new Thickness(12,0,12,100),MaxWidth=340};videoLayer.Children.Add(menu);
        KeyboardNavigation.SetTabNavigation(menu,KeyboardNavigationMode.Cycle);
        menu.AddHandler(KeyDownEvent,(_,e)=>{
            if(e.Key==Key.Left){if(menuBack!=null)menuBack();else ClosePlayerMenu();e.Handled=true;return;}
            if(e.Key is not (Key.Up or Key.Down or Key.Home or Key.End))return;
            var items=menu.GetVisualDescendants().OfType<Control>().Where(c=>c is Button or CheckBox or ComboBox or Slider&&c.IsEffectivelyVisible&&c.IsEnabled&&c.Focusable).ToArray();if(items.Length==0)return;
            int current=Array.FindIndex(items,c=>ReferenceEquals(c,TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement()));
            int target=e.Key==Key.Home?0:e.Key==Key.End?items.Length-1:(current+(e.Key==Key.Down?1:-1)+items.Length)%items.Length;items[target].Focus();e.Handled=true;
        },Avalonia.Interactivity.RoutingStrategies.Tunnel);
        status.Foreground=AppTheme.Brush("playerInk");var info=new Border{Child=status,Background=AppTheme.Brush("playerSurface"),Padding=new Thickness(8),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(12)};info.IsVisible=true;status.PropertyChanged+=(_,change)=>{if(change.Property==TextBlock.TextProperty)info.IsVisible=status.Text is not ("Воспроизведение" or "Пауза");};videoLayer.Children.Add(info);
        var fullscreenFiles=fullscreenFilesButton=PB("Файлы текущего каталога","list",ToggleFiles);fullscreenFiles.HorizontalAlignment=HorizontalAlignment.Right;fullscreenFiles.VerticalAlignment=VerticalAlignment.Top;fullscreenFiles.Margin=new Thickness(12);fullscreenFiles.IsVisible=Fullscreen&&remote==null;videoLayer.Children.Add(fullscreenFiles);
        videoLayer.PointerPressed+=(_,e)=>{if(ReferenceEquals(e.Source,videoLayer)||ReferenceEquals(e.Source,surface))ClosePlayerMenu(false);};
        var main=new Grid{RowDefinitions=new RowDefinitions("Auto,*")};main.Children.Add(playerHeader);Grid.SetRow(videoLayer,1);main.Children.Add(videoLayer);
        playerLayout=new ShellGrid();playerLayout.Children.Add(new Border());playerLayout.Children.Add(new Border());Grid.SetColumn(main,2);playerLayout.Children.Add(main);Grid.SetColumn(playerFiles,3);playerLayout.Children.Add(playerFiles);playerLayout.SetPanels(0,0,0,false);Content=playerLayout;
        SizeChanged+=(_,_)=>menu.MaxWidth=Math.Max(200,videoLayer.Bounds.Width-24);
        AddHandler(KeyDownEvent,(_,e)=>{if(e.Key==Key.Escape&&menu.IsVisible){ClosePlayerMenu();e.Handled=true;}},Avalonia.Interactivity.RoutingStrategies.Tunnel);
        if(remote==null)_=scope.RunAsync(async ct=>{var result=await library.ReadAsync(ct);if(!result.Success)return;var current=result.Value!.Videos.FirstOrDefault(v=>v.Id==video);if(current==null)return;var path=Path.GetDirectoryName(current.DisplayPath);directoryFiles=result.Value.Videos.Where(v=>v.Availability=="available"&&string.Equals(Path.GetDirectoryName(v.DisplayPath),path,MediaHub.Infrastructure.FileSystemPaths.Comparison)).OrderBy(v=>v.FileName,StringComparer.CurrentCultureIgnoreCase).ToArray();await Dispatcher.UIThread.InvokeAsync(()=>{title.Text=current.Metadata.Title;ToolTip.SetTip(title,current.Metadata.Title);previous.IsEnabled=next.IsEnabled=directoryFiles.Length>1;if(filesOpen)RenderFiles();});});
    }
    void StepDirectory(int delta){if(directoryFiles.Length<2)return;int i=Array.FindIndex(directoryFiles,f=>f.Id==video);openFile(directoryFiles[(i+delta+directoryFiles.Length)%directoryFiles.Length].Id);}
    void ToggleFiles(){if(remote!=null)return;filesOpen=!filesOpen;playerLayout.SetPanels(0,0,filesOpen?280:0,true);RenderFiles();foreach(var button in new[]{filesButton,fullscreenFilesButton})if(button!=null){var label=filesOpen?"Скрыть файлы текущего каталога":"Показать файлы текущего каталога";AutomationProperties.SetName(button,label);ToolTip.SetTip(button,label);button.BorderThickness=new Thickness(1);button.BorderBrush=filesOpen?AppTheme.Brush("accent"):Brushes.Transparent;}if(!filesOpen)(Fullscreen?fullscreenFilesButton:filesButton)?.Focus();}
    void RenderFiles(){
        if(!filesOpen){playerFiles.Content=null;return;}
        var rows=Ui.Column(4);foreach(var f in directoryFiles){var label=Ui.Text(f.FileName,"control");label.TextWrapping=TextWrapping.NoWrap;label.TextTrimming=TextTrimming.CharacterEllipsis;var b=Ui.Button("Открыть файл: "+f.FileName,()=>{if(f.Id!=video)openFile(f.Id);},f.Id==video?"active":"flat");b.Content=Ui.Column(2,label,Ui.Text(f.Id==video?"Открыто":f.Progress is {Watched:true}?"Просмотрено":f.Progress is {PositionMs:>0} p?"Начато · "+Time(p.PositionMs):"Не начато","caption"));b.HorizontalAlignment=HorizontalAlignment.Stretch;b.HorizontalContentAlignment=HorizontalAlignment.Stretch;rows.Children.Add(b);}
        var current=directoryFiles.FirstOrDefault(f=>f.Id==video);var path=Ui.Text(Path.GetDirectoryName(current?.DisplayPath)??"","caption");path.TextWrapping=TextWrapping.NoWrap;path.TextTrimming=TextTrimming.CharacterEllipsis;ToolTip.SetTip(path,path.Text);
        var panel=new Grid{Width=280,HorizontalAlignment=HorizontalAlignment.Left,RowDefinitions=new RowDefinitions("Auto,*"),Background=AppTheme.Brush("surface")};panel.Children.Add(new Border{Child=Ui.Column(4,Ui.Grid("*,32",Ui.Text("Файлы · "+directoryFiles.Length,"section"),Ui.IconButton("Закрыть список файлов","chevron-right",ToggleFiles)),path),Padding=new Thickness(12,8)});var list=Ui.Scroll(new Border{Child=rows,Padding=new Thickness(8)});Grid.SetRow(list,1);panel.Children.Add(list);playerFiles.Content=panel;Motion.Enter(playerFiles);
    }
    void ClosePlayerMenu(bool restoreFocus=true){bool opened=menu.IsVisible;menu.IsVisible=false;menuBack=null;if(opened&&restoreFocus&&Current)settingsButton?.Focus();}
    void ShowPlayerMenu(){
        if(menu.IsVisible){ClosePlayerMenu();return;}
        Button Option(string text,Action action){var b=Ui.Button(text,action,"flat");b.Foreground=AppTheme.Brush("playerInk");b.HorizontalAlignment=HorizontalAlignment.Stretch;b.HorizontalContentAlignment=HorizontalAlignment.Left;b.Resources["ButtonBackgroundPointerOver"]=AppTheme.Brush("playerHover");return b;}
        void ClearControls(){foreach(var control in new Control[]{delays,watchedButton,autoNext,nextButton!})if(control.Parent is Panel panel)panel.Children.Remove(control);}
        void Present(Control content){menu.Child=Ui.Scroll(content);menu.MaxHeight=Math.Max(120,videoLayer.Bounds.Height-116);menu.MaxWidth=Math.Max(200,videoLayer.Bounds.Width-24);menu.IsVisible=true;Motion.Enter(menu);var shown=menu.Child;Dispatcher.UIThread.Post(()=>{if(Current&&menu.IsVisible&&ReferenceEquals(shown,menu.Child))menu.GetVisualDescendants().OfType<Button>().FirstOrDefault(b=>b.IsEffectivelyVisible&&b.IsEnabled)?.Focus();},DispatcherPriority.Loaded);}
        void Sub(string name,Control content){menuBack=Main;Present(Ui.Column(4,Option("‹ "+name,Main),content));}
        void Tracks(string name,ComboBox model){var list=Ui.Column(4);foreach(var item in model.ItemsSource?.Cast<object>()??[]){var selected=Equals(model.SelectedItem,item);list.Children.Add(Option((selected?"✓ ":"")+item,()=>{model.SelectedItem=item;ClosePlayerMenu();}));}if(list.Children.Count==0)list.Children.Add(Option("Нет доступных дорожек",()=>{}));Sub(name,list);}
        void Main(){
            menuBack=null;
            ClearControls();
            Present(Ui.Column(4,
                Option("Скорость воспроизведения ›",()=>{var list=Ui.Column(4);for(int i=0;i<rate.ItemCount;i++){int index=i;list.Children.Add(Option((rate.SelectedIndex==i?"✓ ":"")+rate.Items[i],()=>{rate.SelectedIndex=index;ClosePlayerMenu();}));}Sub("Скорость",list);}),
                Option("Аудиодорожка ›",()=>Tracks("Аудиодорожка",audio)),
                Option("Субтитры ›",()=>{Tracks("Субтитры",subtitles);if(menu.Child is ScrollViewer{Content:Border{Child:StackPanel column}})column.Children.Add(Option("Добавить субтитры",()=>{ClosePlayerMenu();_ =AddSubtitleAsync(chooseSubtitle);}));}),
                Option("Синхронизация ›",()=>Sub("Синхронизация",Ui.Column(4,delays,Option("Аудио −50 мс",()=>Delay(false,-50)),Option("Аудио +50 мс",()=>Delay(false,50)),Option("Субтитры −50 мс",()=>Delay(true,-50)),Option("Субтитры +50 мс",()=>Delay(true,50)),Option("Сбросить задержки",()=>{audioDelay=subtitleDelay=0;ApplyDelays();})))),
                Option(remote==null?"Просмотр и следующая серия ›":"Отметка просмотра ›",()=>Sub("Просмотр",remote==null?Ui.Column(8,watchedButton,autoNext,nextButton!):Ui.Column(8,watchedButton)))));
        }
        delays.Foreground=watchedButton.Foreground=autoNext.Foreground=AppTheme.Brush("playerInk");if(nextButton!=null)nextButton.Foreground=AppTheme.Brush("playerInk");ClearControls();menu.Child=null;Main();
    }
}
