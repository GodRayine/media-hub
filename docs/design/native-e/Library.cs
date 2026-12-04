using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace MediaHub.NativeE;

sealed partial class PrototypeWindow
{
    readonly Dictionary<Film,Button> coverButtons=new();
    bool editingMetadata;
    bool selectionInResults=true;
    void RenderLibrary()
    {
        var title=folder!=""?folder:filter=="continue"?"Не досмотрено":"Вся медиатека";
        var caption=Kit.Text(title,"section");caption.TextWrapping=TextWrapping.NoWrap;caption.TextTrimming=TextTrimming.CharacterEllipsis;ToolTip.SetTip(caption,title);
        var heading=Kit.Grid("*,Auto",caption,Kit.Row(4,
            Kit.IconButton(reverse?"Сортировка: ранние сначала":"Сортировка: недавние сначала","arrows-sort",()=>{reverse=!reverse;RenderLibrary();}),
            Kit.IconButton("Импортировать","plus",ShowImport),Kit.IconButton("Торрент / magnet","download",ShowTorrent)));
        var header=Kit.Panel(heading,"bg",new Thickness(16,8),new Thickness(0,0,0,1));header.Name="LibraryHeader";
        var results=Samples.Films.Where(f=>(folder==""||f.Folder==folder||f.Folder.StartsWith(folder+"/",StringComparison.Ordinal))&&(filter!="continue"||(CurrentPosition(f)>0&&!Completed(f)))&&
            (query==""||f.Name.Contains(query,StringComparison.OrdinalIgnoreCase)||f.File.Contains(query,StringComparison.OrdinalIgnoreCase))).ToArray();
        if(reverse)Array.Reverse(results);
        if(results.Length>0&&!results.Contains(selected)){selected=results[0];editingMetadata=false;}
        selectionInResults=results.Contains(selected);if(!selectionInResults)editingMetadata=false;
        coverButtons.Clear();Control content;
        if(results.Length==0)content=Kit.Panel(Kit.Column(12,Kit.Text("Ничего не найдено","section"),
            Kit.Text("Измените запрос или вернитесь в «Медиатеку», чтобы показать все видео.","body"),
            Kit.Button("Медиатека",()=>{query="";folder="";filter="all";Build();},"list")),"bg",new Thickness(24));
        else
        {
            var wrap=new WrapPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(16)};
            foreach(var film in results)
            {
                var button=Kit.Button(film.Name,()=>{selected=film;editingMetadata=false;UpdateCoverSelection();RenderInspector();},flat:true);
                var picture=new Grid{Width=160,Height=90,ClipToBounds=true};picture.Children.Add(Kit.Picture(film.Image,90,160));
                var status=Completed(film)?"Просмотрено":CurrentPosition(film)>0?"Начато · "+PositionTime(film,CurrentPosition(film)):"";
                if(status!="")
                {
                    var badge=Kit.Panel(Kit.Text(status,"caption","playerInk"),"playerSurface",new Thickness(6,2));
                    badge.HorizontalAlignment=HorizontalAlignment.Left;badge.VerticalAlignment=VerticalAlignment.Top;badge.Margin=new Thickness(4);badge.CornerRadius=new CornerRadius(3);
                    picture.Children.Add(badge);
                }
                var name=new CardTitle(film.Name);button.PointerEntered+=(_,_)=>name.Start();button.PointerExited+=(_,_)=>{if(!button.IsPointerOver)name.Stop();};
                if(Motion.Reduced)ToolTip.SetTip(button,film.Name);
                button.Content=Kit.Column(4,picture,name,Kit.Text(film.Year+"   "+film.Duration,"caption","muted"));
                button.Width=176;button.Padding=new Thickness(6);button.BorderThickness=new Thickness(2);button.Margin=new Thickness(0,0,12,12);
                button.VerticalAlignment=VerticalAlignment.Top;button.VerticalContentAlignment=VerticalAlignment.Top;
                AutomationProperties.SetName(button,film.Name+(status==""?"":", "+status));
                button.AddHandler(InputElement.PointerPressedEvent,(_,e)=>{
                    if(e.ClickCount==2&&e.GetCurrentPoint(button).Properties.IsLeftButtonPressed){StartPlayer(film);e.Handled=true;}
                },Avalonia.Interactivity.RoutingStrategies.Tunnel);
                button.AddHandler(InputElement.KeyDownEvent,(_,e)=>{if(e.Key==Key.Enter){StartPlayer(film);e.Handled=true;}},Avalonia.Interactivity.RoutingStrategies.Tunnel);
                coverButtons[film]=button;wrap.Children.Add(button);
            }
            UpdateCoverSelection();content=Kit.Scroll(wrap);
        }
        footerSummary.Text=$"{results.Length} видео     Папки и файлы на этом компьютере";
        var layout=new Grid{RowDefinitions=new RowDefinitions("Auto,*")};layout.Children.Add(header);Grid.SetRow(content,1);layout.Children.Add(content);
        center.Content=layout;RenderInspector();Adapt();
    }
    void UpdateCoverSelection()
    {
        foreach(var (film,button) in coverButtons)
        {
            var active=film==selected;
            button.Background=Kit.Brush(active?"selected":"bg");button.BorderBrush=active?Kit.Brush("accent"):Brushes.Transparent;
            foreach(var state in new[]{"PointerOver","Pressed"})
            {
                button.Resources["ButtonBackground"+state]=Kit.Brush(active?"selected":state=="PointerOver"?"hover":"selected");
                button.Resources["ButtonBorderBrush"+state]=active?Kit.Brush("accent"):Brushes.Transparent;
            }
            button.Resources["ButtonBackgroundDisabled"]=button.Background;
            button.Resources["ButtonBorderBrushDisabled"]=button.BorderBrush;
        }
    }
    void RenderInspector()
    {
        if(page!="library"){inspector.Content=null;return;}
        var toggle=Kit.IconButton(details?"Скрыть правую панель":"Показать правую панель",details?"chevron-right":"chevron-left",()=>{details=!details;RenderInspector();Adapt(true);});
        if(!details){toggle.VerticalAlignment=VerticalAlignment.Top;toggle.Margin=new Thickness(0,8,0,0);inspector.Content=Kit.Panel(toggle,"surface",new Thickness(0),new Thickness(1,0,0,0));return;}
        var panelHeader=Kit.Panel(Kit.Grid("*,Auto",Kit.Text("Свойства","section"),toggle),"surface",new Thickness(16,8,0,8),new Thickness(0,0,0,1));
        Control Panel(Control content)
        {
            var p=new Grid{RowDefinitions=new RowDefinitions("Auto,*")};p.Children.Add(panelHeader);Grid.SetRow(content,1);p.Children.Add(content);return Kit.Panel(p,"surface",new Thickness(0),new Thickness(1,0,0,0));
        }
        if(!selectionInResults)
        {
            inspector.Content=Panel(Kit.Panel(Kit.Column(12,Kit.Text("Нет выбранного видео","section"),
                Kit.Text("В текущей выдаче нет видео. Измените запрос или вернитесь в «Медиатеку».","body","muted")),"surface",new Thickness(16)));
            return;
        }
        var f=selected;
        if(editingMetadata){inspector.Content=Panel(Kit.Panel(PropertyEditor(f),"surface",new Thickness(16)));return;}
        var heading=Kit.Column(12,Kit.Picture(f.Image,156),Kit.Column(6,Kit.Text(f.Name,"display"),Kit.Text(f.Year+"   "+f.Duration+"   "+f.Size,"supporting","muted")));
        var about=Kit.Column(8,Kit.Text("О видео","section"),Kit.Text(f.Synopsis,"body"));about.Margin=new Thickness(0,24,0,0);
        var meta=Kit.Column(8,Kit.Text("Файл","section"),Kit.Text(f.File,"supporting"),Kit.Text("Media\\"+f.Folder,"caption","muted"),
            Kit.Text("1920 × 1080   MKV / MP4","supporting","muted"),
            Kit.Button("Сведения и название",ShowMetadata,"adjustments-horizontal",flat:true),
            Kit.Button(Completed(f)?"Сбросить просмотр":"Отметить просмотренным",()=>{var completed=Completed(f);f.Watched=!completed;positions[f.File]=completed?0:100;RenderLibrary();},"check",flat:true));meta.Margin=new Thickness(0,24,0,0);
        var scroll=Kit.Scroll(Kit.Column(0,heading,about,meta));scroll.Name="InspectorScroll";
        scroll.VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Visible;
        inspector.Content=Panel(Kit.Panel(scroll,"surface",new Thickness(16)));
    }
    void PreparePlayback(Film film)
    {
        selected=film;
        if(CurrentPosition(film)>=100){film.Watched=true;positions[film.File]=0;}
        playing=true;
    }
    void StartPlayer(Film film){PreparePlayback(film);sidebarCollapsed=true;Navigate("player");}
    Control PropertyEditor(Film original)
    {
        var title=Field(original.Name);AutomationProperties.SetName(title,"Название видео");
        var year=Field(original.Year);AutomationProperties.SetName(year,"Год выпуска");
        return Kit.Column(8,Kit.Text("Название","control"),title,Kit.Text("Год выпуска","control"),year,
            Kit.Button("Сохранить в примере",()=>{
                if(string.IsNullOrWhiteSpace(title.Text)){title.Focus();return;}
                selected=original with{Name=title.Text.Trim(),Year=year.Text?.Trim()??""};Samples.Films[Array.IndexOf(Samples.Films,original)]=selected;
                editingMetadata=false;RenderLibrary();
            },primary:true),Kit.Button("Отмена",()=>{editingMetadata=false;RenderInspector();}));
    }
}
