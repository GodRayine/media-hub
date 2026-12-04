using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace MediaHub.NativeE;

sealed partial class PrototypeWindow
{
    const double PlayerFilesWidth=280;
    bool playerFilesOpen;
    Button? playerFilesToggle,activePlayerFile;
    Film[] DirectoryFilms()=>Samples.Films.Where(f=>f.Folder==selected.Folder)
        .OrderBy(f=>f.File,StringComparer.CurrentCultureIgnoreCase).ToArray();
    Button PlayerFilesButton(bool fullscreen=false)
    {
        var label=playerFilesOpen?"Скрыть файлы текущего каталога":"Показать файлы текущего каталога";
        var b=fullscreen?PlayerButton(label,"list",TogglePlayerFiles):Kit.IconButton(label,"list",TogglePlayerFiles);
        b.Name="PlayerFilesToggle";playerFilesToggle=b;StylePlayerFilesButton(fullscreen);return b;
    }
    void StylePlayerFilesButton(bool fullscreen)
    {
        if(playerFilesToggle is not {} b)return;
        var label=playerFilesOpen?"Скрыть файлы текущего каталога":"Показать файлы текущего каталога";
        AutomationProperties.SetName(b,label);ToolTip.SetTip(b,label);
        b.Background=Kit.Brush(fullscreen?(playerFilesOpen?"playerSelected":"playerSurface"):(playerFilesOpen?"selected":"bg"));
        b.BorderThickness=new Thickness(1);b.BorderBrush=playerFilesOpen?Kit.Brush("accent"):Brushes.Transparent;
        foreach(var state in new[]{"PointerOver","Pressed"})
        {
            b.Resources["ButtonBackground"+state]=Kit.Brush(fullscreen?"playerHover":playerFilesOpen?"selected":"hover");
            b.Resources["ButtonBorderBrush"+state]=b.BorderBrush;
        }
    }
    void TogglePlayerFiles()
    {
        playerFilesOpen=!playerFilesOpen;
        if(playerFilesOpen)RenderPlayerFiles();
        StylePlayerFilesButton(playerFullscreen);Adapt(true);
        if(playerFilesOpen)Motion.Enter(inspector);else playerFilesToggle?.Focus();
    }
    void OpenPlayerFile(Film film)
    {
        if(film.File==selected.File)return;
        PreparePlayback(film);RenderPlayer();RenderPlayerFiles();Adapt();
        activePlayerFile?.Focus();activePlayerFile?.BringIntoView();
    }
    void RenderPlayerFiles()
    {
        activePlayerFile=null;
        if(!playerFilesOpen){inspector.Content=null;return;}
        var films=DirectoryFilms();
        var header=Kit.Grid("*,32",Kit.Text("Файлы · "+films.Length,"section"),Kit.IconButton("Закрыть список файлов","chevron-right",TogglePlayerFiles));
        var directory="Media\\"+selected.Folder.Replace('/','\\');
        var path=Kit.Text(directory,"caption","muted");path.TextWrapping=TextWrapping.NoWrap;path.TextTrimming=TextTrimming.CharacterEllipsis;ToolTip.SetTip(path,directory);
        var heading=Kit.Panel(Kit.Column(4,header,path),"surface",new Thickness(12,8),new Thickness(0,0,0,1));
        var rows=Kit.Column(4);
        foreach(var film in films)
        {
            var active=film.File==selected.File;
            var name=Kit.Text(film.File,"control");name.TextWrapping=TextWrapping.NoWrap;name.TextTrimming=TextTrimming.CharacterEllipsis;
            var state=active?"Открыто":Completed(film)?"Просмотрено":CurrentPosition(film)>0?"Начато · "+PositionTime(film,CurrentPosition(film)):"Не начато";
            var caption=Kit.Text(state+"   "+film.Duration,"caption","muted");
            var icon=Kit.Icon(active?"player-play":"movie");icon.VerticalAlignment=VerticalAlignment.Top;icon.Margin=new Thickness(0,3,6,0);
            var button=Kit.Button("Открыть файл: "+film.File,()=>OpenPlayerFile(film),flat:true);
            button.Content=Kit.Grid("22,*",icon,Kit.Column(2,name,caption));
            button.HorizontalAlignment=HorizontalAlignment.Stretch;button.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            button.Padding=new Thickness(8);button.BorderThickness=new Thickness(2);button.BorderBrush=active?Kit.Brush("accent"):Brushes.Transparent;
            button.Background=Kit.Brush(active?"selected":"surface");ToolTip.SetTip(button,film.File);
            foreach(var hover in new[]{"PointerOver","Pressed"})
            {
                button.Resources["ButtonBackground"+hover]=Kit.Brush(active?"selected":"hover");
                button.Resources["ButtonBorderBrush"+hover]=button.BorderBrush;
            }
            if(active)activePlayerFile=button;rows.Children.Add(button);
        }
        var scroll=Kit.Scroll(rows);scroll.Name="PlayerFilesScroll";
        scroll.VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto;
        var content=new Grid{RowDefinitions=new RowDefinitions("Auto,*")};content.Children.Add(heading);
        var list=Kit.Panel(scroll,"surface",new Thickness(8));Grid.SetRow(list,1);content.Children.Add(list);
        // Keep filenames at their normal measure while the outer column slides closed.
        var panel=Kit.Panel(content,"surface",new Thickness(0),new Thickness(1,0,0,0));
        panel.Width=PlayerFilesWidth;panel.HorizontalAlignment=HorizontalAlignment.Left;panel.Name="PlayerFilesPane";
        inspector.Content=panel;
    }
}
