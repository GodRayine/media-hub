using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MediaHub.Application.Contracts;
namespace MediaHub.Desktop;

sealed partial class DocumentReader {
    readonly Grid readerContent=new(){ColumnDefinitions=new("*,Auto"),ClipToBounds=true};
    readonly Border readerPanel=new(){IsVisible=false,Width=296,HorizontalAlignment=HorizontalAlignment.Right};
    string readerPanelKind="",readerSearchQuery="";IReadOnlyList<ReaderSearchHit> readerSearchHits=[];
    CancellationTokenSource? readerSearchStop;int readerPanelTicket;
    ReaderRaster? bitmapRaster;Bitmap? pdfBitmap;
    bool PanelOverlays=>Bounds.Width<760;
    double ReadingWidth=>Math.Max(160,(Bounds.Width>0?Bounds.Width:900)-(readerPanel.IsVisible&&!PanelOverlays?296:0));
    void InitializeReaderLayout(){
        layout.Children.Add(toolbar);readerContent.Children.Add(body);Grid.SetColumn(readerPanel,1);readerContent.Children.Add(readerPanel);Grid.SetRow(readerContent,1);layout.Children.Add(readerContent);Grid.SetRow(commands,2);layout.Children.Add(commands);Child=layout;
        body.Background=AppTheme.Brush("sidebar");SizeChanged+=(_,_)=>PlaceReaderPanel();status.PropertyChanged+=(_,e)=>{if(e.Property==TextBlock.TextProperty){status.IsVisible=!string.IsNullOrWhiteSpace(status.Text);UpdateTouchCommandsVisibility();}};
        body.PointerPressed+=(_,e)=>{if(e.Source is Visual source&&!source.GetSelfAndVisualAncestors().OfType<Control>().Any(c=>c is Button or TextBox or ComboBox or ScrollBar))Focus();};
    }
    void FocusReadingSurface(){if(TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is null or Window)Focus();}
    Button ReaderIcon(string label,string icon,Action action)=>Ui.IconButton(label,icon,action);
    void UpdateTouchCommandsVisibility(){if(touch)commands.IsVisible=page!=null&&(page.Sections>1||(bookWindow?.Parts.Length??0)>BookWindow.Count||!string.IsNullOrWhiteSpace(status.Text));}
    void PresentReaderError(Fault error){
        toolbar.Content=new Border{Child=Ui.Inline(8,ReaderIcon("К документам","arrow-left",()=>_ =Leave()),Ui.Text(info?.Title??"Документ","section")),Padding=new Thickness(12,6),Background=AppTheme.Brush("bg")};
        body.Content=new Border{Child=Ui.Column(16,Ui.Text(error.Message,"error"),Ui.Button(error.Code=="password-required"?"Ввести пароль":"Повторить",()=>{if(error.Code=="password-required")Password();else Run(Open);},"primary")),Padding=new Thickness(24),MaxWidth=660,HorizontalAlignment=HorizontalAlignment.Center};
    }
    void PageScroll(int direction){
        if(page?.Format=="pdf"||scroll==null){Run(()=>Move(direction));return;}
        double end=Math.Max(0,scroll.Extent.Height-scroll.Viewport.Height);double target=Math.Clamp(scroll.Offset.Y+direction*Math.Max(1,scroll.Viewport.Height*.9),0,end);
        if(Math.Abs(target-scroll.Offset.Y)>1)scroll.Offset=new(0,target);else Run(()=>Move(direction));
    }
    Button ReaderListButton(string label,Action action,string style="flat"){
        var button=Ui.Button(label,action,style);button.HorizontalContentAlignment=HorizontalAlignment.Stretch;button.MaxWidth=Math.Max(120,Math.Min(296,Math.Max(220,Bounds.Width-24))-44);if(button.Content is TextBlock caption)caption.TextAlignment=TextAlignment.Left;return button;
    }
    void BuildReaderChrome(){
        if(page==null||info==null)return;body.Background=AppTheme.Brush("sidebar");
        var title=Ui.Text(info.Title,"section");title.TextWrapping=TextWrapping.NoWrap;title.TextTrimming=TextTrimming.CharacterEllipsis;title.VerticalAlignment=VerticalAlignment.Center;ToolTip.SetTip(title,info.Title);AutomationProperties.SetName(title,info.Title);
        var home=ReaderIcon("К документам","arrow-left",()=>_ =Leave());
        var previousLink=ReaderIcon("Вернуться к предыдущему месту","history",()=>Run(async()=>{if(navigation.TryPop(out var previous))await Jump(previous.Section,previous.Anchor,previous.Offset,previous.Revision,false);}));previousLink.IsVisible=!touch&&navigation.Count>0;
        var toggle=ReaderIcon(readerPanel.IsVisible?"Скрыть панель чтения":"Показать панель чтения",readerPanel.IsVisible?"chevron-right":"chevron-left",()=>{if(readerPanel.IsVisible)CloseReaderPanel();else Contents();});
        toggle.IsVisible=!touch;
        var more=ReaderIcon("Действия с документом","dots",()=>{});more.Click+=(_,_)=>ReaderMenu(more);
        var actions=Ui.Inline(4,ReaderIcon("Поиск в документе","search",Search),toggle,more);
        var header=Ui.Grid("Auto,*,Auto",Ui.Inline(4,home,previousLink),title,actions);title.Margin=new Thickness(8,0,12,0);
        if(!touch&&Bounds.Width>0&&Bounds.Width<420){header.ColumnDefinitions=new("Auto,*");Grid.SetColumn(actions,1);Grid.SetRow(actions,1);header.RowDefinitions=new("Auto,Auto");actions.HorizontalAlignment=HorizontalAlignment.Right;}
        toolbar.Content=new Border{Child=header,Padding=touch?new Thickness(4,0):new Thickness(12,6),Background=AppTheme.Brush("bg"),BorderBrush=AppTheme.Brush("divider"),BorderThickness=new Thickness(0,0,0,1)};

        var previous=ReaderIcon("Предыдущая страница или часть главы","chevron-left",()=>Run(()=>Move(-1)));previous.IsEnabled=section>0||bookStart>0;
        var next=ReaderIcon("Следующая страница или часть главы","chevron-right",()=>Run(()=>Move(1)));next.IsEnabled=section+1<page.Sections||bookWindow!=null&&bookStart+BookWindow.Count<bookWindow.Parts.Length;
        var number=new TextBox{Text=(section+1).ToString(),Width=64,MinHeight=Ui.MinimumControlHeight,Padding=new Thickness(6,4),TextAlignment=TextAlignment.Center,FontSize=Typography.Size("input")};AutomationProperties.SetName(number,page.Format=="pdf"?"Номер страницы":"Номер раздела");
        number.KeyDown+=(_,e)=>{if(e.Key!=Key.Enter)return;e.Handled=true;if(int.TryParse(number.Text,out int target)&&target>=1&&target<=page.Sections)Run(()=>Jump(target-1,"",0));else status.Text="Введите номер от 1 до "+page.Sections+".";};
        int parts=Math.Max(1,((bookWindow?.Parts.Length??0)+BookWindow.Count-1)/BookWindow.Count);
        string bookLocation=(touch?"":"Раздел ")+(section+1)+" / "+page.Sections+(parts>1?" · "+(bookStart/BookWindow.Count+1)+" / "+parts:"");
        var location=page.Format=="pdf"?Ui.Inline(4,previous,number,Ui.Text("/ "+page.Sections,"metric"),next):Ui.Inline(4,previous,Ui.Text(bookLocation,"metric"),next);
        if(page.Format!="pdf")AutomationProperties.SetName(location,"Раздел "+(section+1)+" из "+page.Sections+", часть "+(bookStart/BookWindow.Count+1)+" из "+parts);
        foreach(var label in location.Children.OfType<TextBlock>())label.VerticalAlignment=VerticalAlignment.Center;
        if(page.Format!="pdf"&&page.Sections>1)ToolTip.SetTip(location,"Раздел "+(section+1)+" из "+page.Sections+". Переход между разделами — в содержании.");
        var zoomOut=Ui.Button("−",()=>Reflow(-.1),"flat");AutomationProperties.SetName(zoomOut,page.Format=="pdf"?"Уменьшить страницу":"Уменьшить текст");zoomOut.MinWidth=Math.Max(32,Ui.MinimumControlHeight);
        var zoomIn=Ui.Button("+",()=>Reflow(.1),"flat");AutomationProperties.SetName(zoomIn,page.Format=="pdf"?"Увеличить страницу":"Увеличить текст");zoomIn.MinWidth=Math.Max(32,Ui.MinimumControlHeight);
        var zoomLabel=Ui.Text(Math.Round(zoom*100)+"%","metric");zoomLabel.VerticalAlignment=VerticalAlignment.Center;
        status.TextWrapping=TextWrapping.Wrap;status.MaxLines=2;status.VerticalAlignment=VerticalAlignment.Center;status.Margin=new Thickness(12,0);
        if(status.Parent is Panel old)old.Children.Remove(status);
        var footer=Ui.Grid("Auto,*,Auto",location,status,touch?new Border():Ui.Inline(4,zoomOut,zoomLabel,zoomIn));
        if(touch)location.IsVisible=page.Sections>1||(bookWindow?.Parts.Length??0)>BookWindow.Count;
        if(Bounds.Width>0&&Bounds.Width<640){footer.ColumnDefinitions=new("*,Auto");footer.RowDefinitions=new("Auto,Auto");Grid.SetColumn(status,0);Grid.SetRow(status,1);Grid.SetColumnSpan(status,2);Grid.SetColumn(footer.Children[2],1);status.Margin=new Thickness(4,4,0,0);}
        commands.Content=new Border{Child=footer,Padding=new Thickness(12,6),Background=AppTheme.Brush("bg"),BorderBrush=AppTheme.Brush("divider"),BorderThickness=new Thickness(0,1,0,0)};
        UpdateTouchCommandsVisibility();PlaceReaderPanel();
    }
    void ReaderMenu(Button anchor){
        var popup=new Flyout{Placement=PlacementMode.BottomEdgeAlignedRight};var rows=Ui.Column(4);
        void Item(string label,string icon,Action action){var button=Ui.Button(label,()=>{popup.Hide();action();},"flat");button.Content=Ui.IconLabel(icon,label);button.HorizontalAlignment=HorizontalAlignment.Stretch;rows.Children.Add(button);}
        if(touch&&navigation.Count>0)Item("К предыдущему месту","history",()=>Run(async()=>{if(navigation.TryPop(out var previous))await Jump(previous.Section,previous.Anchor,previous.Offset,previous.Revision,false);}));
        Item("Содержание","list",Contents);Item("Закладки","books",Bookmarks);
        if(touch){
            var label=Ui.Text(page?.Format=="pdf"?"Масштаб страницы":"Размер текста","label");label.Margin=new Thickness(10,8,0,0);rows.Children.Add(label);
            var value=Ui.Text(Math.Round(zoom*100)+"%","metric");value.VerticalAlignment=VerticalAlignment.Center;value.HorizontalAlignment=HorizontalAlignment.Center;
            var minus=ReaderIcon("Уменьшить размер","minus",()=>{popup.Hide();Reflow(-.1);});var plus=ReaderIcon("Увеличить размер","plus",()=>{popup.Hide();Reflow(.1);});rows.Children.Add(Ui.Grid("48,*,48",minus,value,plus));
            if(toggleTheme!=null)Item("Сменить тему","sun",toggleTheme);
        }
        if(page?.Format=="pdf"){rows.Children.Add(new Border{Height=1,Background=AppTheme.Brush("divider"),Margin=new Thickness(0,4)});Item("Выделить текст","file-text",()=>Annotation("highlight"));Item("Добавить заметку","plus",()=>Annotation("note"));Item("Комментарии","list",Comments);}
        rows.Children.Add(new Border{Height=1,Background=AppTheme.Brush("divider"),Margin=new Thickness(0,4)});Item("Версии документа","history",Versions);Item("Экспортировать копию","download",()=>Run(async()=>{var result=await export(revision,stop.Token);if(Current&&Result(result))status.Text="Копия документа сохранена.";}));
        popup.Content=new Border{Child=Ui.Scroll(rows),Padding=new Thickness(4),MinWidth=220,MaxWidth=Math.Max(220,Bounds.Width-24),MaxHeight=Math.Max(96,Bounds.Height-60)};popup.ShowAt(anchor);
    }
    void PresentReaderPanel(string kind,string title,Control content){
        // Only opening changes the reading width. Refreshing an already open
        // panel must not sample a newly rendered, not yet laid out page.
        bool opening=!readerPanel.IsVisible;var position=opening&&page!=null?Position():null;
        readerPanelKind=kind;readerPanelTicket++;readerPanel.IsVisible=true;readerPanel.Background=AppTheme.Brush("surface");readerPanel.BorderBrush=AppTheme.Brush("divider");readerPanel.BorderThickness=new Thickness(1,0,0,0);
        void Bound(Control control){if(control is Button or TextBox)control.MaxWidth=Math.Max(120,Math.Min(296,Math.Max(220,Bounds.Width-24))-44);if(control is Panel panel)foreach(var child in panel.Children)Bound(child);else if(control is Decorator decorator&&decorator.Child!=null)Bound(decorator.Child);else if(control is ContentControl item&&item.Content is Control child)Bound(child);}Bound(content);
        var tabs=new ComboBox{ItemsSource=page?.Format=="pdf"?new[]{"Содержание","Поиск","Закладки","Комментарии","Версии"}:new[]{"Содержание","Поиск","Закладки","Версии"},SelectedItem=title,HorizontalAlignment=HorizontalAlignment.Stretch,MinHeight=Ui.MinimumControlHeight,FontSize=Typography.Size("control")};AutomationProperties.SetName(tabs,"Раздел панели чтения");
        tabs.SelectionChanged+=(_,_)=>{if(tabs.SelectedItem is not string selected||selected==title)return;switch(selected){case "Содержание":Contents();break;case "Поиск":Search();break;case "Закладки":Bookmarks();break;case "Комментарии":Comments();break;case "Версии":Versions();break;}};
        var heading=Ui.Grid("*,Auto",tabs,ReaderIcon("Скрыть панель чтения","x",CloseReaderPanel));var pane=new Grid{RowDefinitions=new("Auto,*")};pane.Children.Add(new Border{Child=heading,Padding=new Thickness(12,6),BorderBrush=AppTheme.Brush("divider"),BorderThickness=new Thickness(0,0,0,1)});var scrollPanel=Ui.Scroll(new Border{Child=content,Padding=new Thickness(16)});Grid.SetRow(scrollPanel,1);pane.Children.Add(scrollPanel);readerPanel.Child=pane;
        PlaceReaderPanel();Motion.Enter(readerPanel);if(opening&&page!=null)Render(position);
    }
    void PlaceReaderPanel(){readerPanel.Width=Math.Min(296,Math.Max(220,Bounds.Width-24));Grid.SetColumn(readerPanel,PanelOverlays?0:1);}
    void CloseReaderPanel(){
        if(!readerPanel.IsVisible)return;var position=Position();readerSearchStop?.Cancel();readerPanelTicket++;readerPanel.IsVisible=false;readerPanel.Child=null;if(page!=null)Render(position);
    }
    void RefreshReaderPanel(){if(!readerPanel.IsVisible)return;switch(readerPanelKind){case "contents":Contents();break;case "search":Search();break;case "bookmarks":Bookmarks();break;case "comments":Comments();break;case "versions":PresentVersions();break;}}
    void FollowPanelLink(Action action){if(PanelOverlays)CloseReaderPanel();action();}
    Bitmap PdfBitmap(ReaderRaster raster){
        if(ReferenceEquals(bitmapRaster,raster)&&pdfBitmap!=null)return pdfBitmap;
        pdfBitmap?.Dispose();var pinned=System.Runtime.InteropServices.GCHandle.Alloc(raster.Bgra,System.Runtime.InteropServices.GCHandleType.Pinned);
        try{pdfBitmap=new Bitmap(Avalonia.Platform.PixelFormat.Bgra8888,Avalonia.Platform.AlphaFormat.Unpremul,pinned.AddrOfPinnedObject(),new PixelSize(raster.Width,raster.Height),new Vector(96,96),raster.Width*4);bitmapRaster=raster;return pdfBitmap;}finally{pinned.Free();}
    }
}
