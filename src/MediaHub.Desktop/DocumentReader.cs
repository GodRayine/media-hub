using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using MediaHub.Application.Contracts;

namespace MediaHub.Desktop;

// Host-owned native reader; the extension supplies document identity, never paths.
sealed partial class DocumentReader : Border,IAsyncDisposable {
    protected override AutomationPeer OnCreateAutomationPeer()=>new ReaderAutomationPeer(this);
    sealed class ReaderAutomationPeer(DocumentReader owner):ControlAutomationPeer(owner){protected override AutomationControlType GetAutomationControlTypeCore()=>AutomationControlType.Document;}
    readonly IDocumentWorkspace service;readonly IManagedCapabilityScope scope;
    readonly CancellationTokenSource stop;readonly Action back,close;readonly Action<string,Control> dialog;readonly Action<string> external;
    readonly Func<Guid,CancellationToken,Task<Result<bool>>> export;
    readonly bool touch;string? pendingAnnotation;
    readonly Action? toggleTheme;
    readonly Grid layout=new(){RowDefinitions=new("Auto,*,Auto")};
    readonly ContentControl toolbar=new(),commands=new(),body=new();readonly TextBlock status=Ui.Text("Открываем документ…","status");
    readonly List<Bitmap> bitmaps=[];readonly List<(ReaderBlock Block,TextBlock Text,int Start,int Length)> textBlocks=[];
    readonly SemaphoreSlim imageGate=new(2,2);
    readonly DispatcherTimer positionTimer,layoutTimer;ScrollViewer? scroll;DocumentInfo? info;ReaderPage? page;
    string? password;ReadingPosition? savedPosition,visiblePosition;double zoom=1;bool loaded,busy,disposed,restoring;int section,request;
    Guid revision;Rect? selected;string selectedText="";double pdfHeight,lastWidth;int renderRequest;readonly Stack<ReadingPosition> navigation=[];
    int bookStart;BookWindow? bookWindow;
    public Guid Id {get;}
    public bool Dark {get;private set;}=AppTheme.Dark;
    public bool Current=>!disposed&&scope.IsCurrent;
    int RasterPixelWidth=>(int)Math.Clamp(Bounds.Width*(touch&&info?.Format=="pdf"?Math.Max(1.5,TopLevel.GetTopLevel(this)?.RenderScaling??1)*zoom:1.5),600,1600);
    bool NeedsSharperPdf=>touch&&page?.Format=="pdf"&&page.Raster is {} raster&&RasterPixelWidth>raster.Width*1.15;
    internal Task SuspendAsync()=>SavePosition();
    internal bool BackPanel(){if(pendingAnnotation!=null){pendingAnnotation=null;status.Text="Выделение отменено.";return true;}if(!readerPanel.IsVisible)return false;CloseReaderPanel();return true;}
    public void UpdateTheme(){
        if(Dark==AppTheme.Dark||!Current)return;var position=page==null?savedPosition:Position();Dark=AppTheme.Dark;status.Foreground=AppTheme.Brush("ink");if(page!=null){Render(position);RefreshReaderPanel();}
    }
    public DocumentReader(Guid id,IDocumentWorkspace service,IManagedCapabilityScope scope,Action back,Action<string,Control> dialog,Action close,Action<string> external,Func<Guid,CancellationToken,Task<Result<bool>>> export,bool touch=false,Action? toggleTheme=null){
        Id=id;this.service=service;this.scope=scope;this.back=back;this.dialog=dialog;this.close=close;this.external=external;this.export=export;this.touch=touch;this.toggleTheme=toggleTheme;
        stop=CancellationTokenSource.CreateLinkedTokenSource(scope.Stopping);Name="DocumentReader";Focusable=true;AutomationProperties.SetName(this,"Область чтения документа");InitializeReaderLayout();
        positionTimer=new(TimeSpan.FromMilliseconds(600),DispatcherPriority.Background,(_,_)=>{positionTimer?.Stop();_ = SavePosition();});
        layoutTimer=new(TimeSpan.FromMilliseconds(180),DispatcherPriority.Background,(_,_)=>{layoutTimer?.Stop();if(Current&&page!=null&&Math.Abs(Bounds.Width-lastWidth)>4){var position=visiblePosition??savedPosition;if(NeedsSharperPdf)Run(()=>Read(position));else Render(position);}});
        SizeChanged+=(_,_)=>{if(page!=null&&Math.Abs(Bounds.Width-lastWidth)>4){restoring=true;positionTimer.Stop();layoutTimer.Stop();layoutTimer.Start();}};
        AttachedToVisualTree+=(_,_)=>{if(loaded)return;loaded=true;Run(Open);};
        KeyDown+=(_,e)=>{if(!Current)return;if(e.Key==Key.Escape&&readerPanel.IsVisible){CloseReaderPanel();e.Handled=true;return;}if(e.Source is TextBox)return;if(e.Key==Key.PageDown){PageScroll(1);e.Handled=true;}else if(e.Key==Key.PageUp){PageScroll(-1);e.Handled=true;}else if(e.Key==Key.F&&e.KeyModifiers.HasFlag(KeyModifiers.Control)){Search();e.Handled=true;}};
    }
    void Run(Func<Task> action){if(busy||!Current)return;_ = Execute(action);}
    async Task Execute(Func<Task> action){
        busy=true;commands.IsEnabled=false;
        try{await action();}catch(OperationCanceledException){if(Current)status.Text="Действие отменено.";}
        catch(Exception e)when(e is not OutOfMemoryException){if(Current){status.Text="Не удалось открыть документ. Предыдущие версии сохранены.";if(toolbar.Content==null)PresentReaderError(new("document-unavailable",status.Text,true));}}
        finally{busy=false;if(Current)commands.IsEnabled=true;}
    }
    bool Result<T>(Result<T> result){if(result.Success)return true;status.Text=result.Error!.Message;if(page==null)PresentReaderError(result.Error);return false;}
    async Task Open(){
        var result=await service.GetAsync(Id,stop.Token);if(!Current||!Result(result))return;info=result.Value!;revision=info.Preferred;
        savedPosition=info.Position is {} position&&info.Revisions.Any(r=>r.Id==position.Revision)?position:null;
        if(savedPosition!=null){revision=savedPosition.Revision;section=savedPosition.Section;zoom=savedPosition.Scale;}await Read(savedPosition);
    }
    async Task Read(ReadingPosition? position=null,bool fromEnd=false){
        int ticket=++request;status.Text="Читаем…";selected=null;selectedText="";
        var result=await service.ReadAsync(Id,revision,section,RasterPixelWidth,password,stop.Token);
        if(!Current||ticket!=request)return;
        if(!Result(result)){if(result.Error!.Code=="password-required")Password();return;}
        page=result.Value!;section=page.Section;bookWindow=page.Format=="pdf"?null:new(page.Blocks);if(bookWindow==null)bookStart=0;
        if(fromEnd&&bookWindow is {Parts.Length:>0}){int at=(bookWindow.Parts.Length-1)/BookWindow.Count*BookWindow.Count;var part=bookWindow.Parts[at];position=new(revision,section,part.Block.Id,part.Start,zoom);}
        info=info! with{Sections=page.Sections};Render(position);RefreshReaderPanel();status.Text=info.Availability?.Message??"";
        await SavePosition();
    }
    void Password(){
        var input=new TextBox{PasswordChar='●'};AutomationProperties.SetName(input,"Пароль PDF");
        dialog("Пароль документа",Ui.Column(16,Ui.Text(password==null?"Пароль используется только в этой открытой читалке.":"Пароль не подошёл. Проверьте ввод и попробуйте ещё раз.",password==null?"muted":"error"),Ui.Text("Пароль","label"),input,Ui.Button("Открыть",()=>{password=input.Text;input.Text="";close();Run(()=>Read(savedPosition));},"primary")));Dispatcher.UIThread.Post(()=>{if(Current&&input.Parent!=null)input.Focus();},DispatcherPriority.Loaded);
    }
    void DisposeImages(){foreach(var bitmap in bitmaps)bitmap.Dispose();bitmaps.Clear();}
    void Render(ReadingPosition? position){
        if(page==null||info==null)return;visiblePosition=position;restoring=true;lastWidth=Bounds.Width;renderRequest++;DisposeImages();textBlocks.Clear();
        AutomationProperties.SetName(this,info.Title+". "+(page.Format=="pdf"?"Страница ":"Раздел ")+(section+1)+" из "+page.Sections+".");
        if(bookWindow!=null)bookStart=bookWindow.Start(position,bookStart);
        BuildReaderChrome();
        scroll=Ui.Scroll(page.Format=="pdf"?Pdf():Book());if(page.Format=="pdf")scroll.HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto;scroll.Margin=new Thickness(12,16,0,16);body.Content=scroll;
        scroll.ScrollChanged+=(_,_)=>{if(!restoring&&Current&&Math.Abs(Bounds.Width-lastWidth)<=4){visiblePosition=Position();positionTimer.Stop();positionTimer.Start();}};
        var currentScroll=scroll;
        Dispatcher.UIThread.Post(()=>{
            if(!Current||!ReferenceEquals(currentScroll,scroll))return;
            Restore(position);restoring=false;visiblePosition=Position();positionTimer.Stop();positionTimer.Start();Motion.Enter(body);FocusReadingSurface();
        },DispatcherPriority.Loaded);
    }
    async Task Leave(){await SavePosition();if(Current)back();}
    async Task Move(int delta){
        if(page==null)return;await SavePosition();
        if(bookWindow!=null&&((delta>0&&bookStart+BookWindow.Count<bookWindow.Parts.Length)||(delta<0&&bookStart>0))){bookStart+=delta*BookWindow.Count;var part=bookWindow.Parts[bookStart];Render(new(revision,section,part.Block.Id,part.Start,zoom));await SavePosition();return;}
        int target=section+delta;if(target<0||target>=page.Sections)return;section=target;await Read(fromEnd:delta<0);
    }
    void Reflow(double delta){if(busy||page==null)return;var position=Position();zoom=Math.Clamp(Math.Round(zoom+delta,1),page.Format=="pdf"?.7:1,2);var target=position with{Scale=zoom};if(NeedsSharperPdf)Run(()=>Read(target));else{Render(target);positionTimer.Start();}}
    Control Pdf(){
        var raster=page!.Raster!;var bitmap=PdfBitmap(raster);
        if(Environment.GetEnvironmentVariable("MEDIAHUB_READER_TRACE")=="1"){
            int dark=0;for(int p=0;p<raster.Bgra.Length;p+=4)if(raster.Bgra[p]<180&&raster.Bgra[p+1]<180&&raster.Bgra[p+2]<180&&raster.Bgra[p+3]>0)dark++;
            Console.Error.WriteLine(System.Text.Json.JsonSerializer.Serialize(new{readerRender=true,revision,raster.Width,raster.Height,dark,sha=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(raster.Bgra)),theme=AppTheme.Dark,section}));
        }
        var width=Math.Clamp(ReadingWidth-48,160,1400)*zoom;var height=pdfHeight=width*raster.Height/raster.Width;
        var image=new Image{Source=bitmap,Stretch=Stretch.Fill,Width=width,Height=height};
        var accessible=new System.Text.StringBuilder("Страница "+(section+1)+". ");
        if(page.Words.Count==0)accessible.Append("На этой странице нет извлечённого текста.");
        foreach(var word in page.Words){if(accessible.Length+word.Text.Length>65536){accessible.Append(" Дальнейший текст страницы не включён в описание.");break;}accessible.Append(word.Text).Append(' ');}
        AutomationProperties.SetName(image,accessible.ToString().TrimEnd());
        var canvas=new Canvas{Width=width,Height=height,Background=Brushes.Transparent};var grid=new Grid{Width=width,Height=height,HorizontalAlignment=HorizontalAlignment.Center};grid.Children.Add(image);grid.Children.Add(canvas);
        Point start=default;bool dragging=false;Avalonia.Controls.Shapes.Rectangle? marker=null;
        void Select(Rect rect){
            var words=page.Words.Where(w=>new Rect(w.X,w.Y,w.Width,w.Height).Intersects(rect)).ToArray();
            if(words.Length>0){rect=new Rect(words.Min(w=>w.X),words.Min(w=>w.Y),words.Max(w=>w.X+w.Width)-words.Min(w=>w.X),words.Max(w=>w.Y+w.Height)-words.Min(w=>w.Y));selectedText=string.Join(' ',words.Select(w=>w.Text));}else selectedText="";
            selected=rect;marker??=new(){Fill=AppTheme.Brush("accent"),Opacity=.28,IsHitTestVisible=false};if(!canvas.Children.Contains(marker))canvas.Children.Add(marker);
            Canvas.SetLeft(marker,rect.X*width);Canvas.SetTop(marker,rect.Y*height);marker.Width=Math.Max(2,rect.Width*width);marker.Height=Math.Max(2,rect.Height*height);
        }
        canvas.PointerPressed+=(_,e)=>{if(touch&&pendingAnnotation==null||!e.GetCurrentPoint(canvas).Properties.IsLeftButtonPressed)return;if(touch){e.PreventGestureRecognition();e.Handled=true;}var p=e.GetPosition(canvas);start=new(Math.Clamp(p.X/width,0,1),Math.Clamp(p.Y/height,0,1));dragging=true;e.Pointer.Capture(canvas);};
        canvas.PointerMoved+=(_,e)=>{if(!dragging)return;var p=e.GetPosition(canvas);var x=Math.Clamp(p.X/width,0,1);var y=Math.Clamp(p.Y/height,0,1);Select(new(Math.Min(x,start.X),Math.Min(y,start.Y),Math.Max(.002,Math.Abs(x-start.X)),Math.Max(.002,Math.Abs(y-start.Y))));};
        canvas.PointerReleased+=(_,e)=>{if(!dragging)return;dragging=false;e.Pointer.Capture(null);if(selected==null){var x=Math.Min(start.X,.98);var y=Math.Min(start.Y,.98);Select(new(x,y,.02,.02));}status.Text=selectedText.Length>0?"Выбрано: "+selectedText:"Выбрано место для заметки.";if(pendingAnnotation is {} kind){pendingAnnotation=null;Annotation(kind);}};
        canvas.PointerCaptureLost+=(_,_)=>dragging=false;
        return grid;
    }
    Control Book(){
        var blocks=new StackPanel{Spacing=18,MaxWidth=660*zoom,HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(16)};int ticket=renderRequest;
        if(bookWindow!.Parts.Length>BookWindow.Count)blocks.Children.Add(Ui.Text("Часть главы "+(bookStart/BookWindow.Count+1)+" из "+((bookWindow.Parts.Length+BookWindow.Count-1)/BookWindow.Count)+" · Продолжение — «Далее».","caption"));
        foreach(var part in bookWindow.Parts.Skip(bookStart).Take(BookWindow.Count)){
            var block=part.Block;var spans=part.Spans();
            if(block.Kind=="image"){
                if(block.Image==null){blocks.Children.Add(Ui.Text(block.Text.Length==0?"Иллюстрация недоступна":block.Text,"muted"));continue;}
                var width=Math.Min(block.ImageWidth,Math.Clamp(ReadingWidth-100,120,600));var height=block.ImageWidth>0?Math.Min(600,block.ImageHeight*width/block.ImageWidth):180;
                var image=new Image{MaxHeight=600,Height=height,Stretch=Stretch.Uniform};AutomationProperties.SetName(image,block.Text.Length>0?block.Text:"Иллюстрация книги");
                var holder=new ContentControl{Content=image,MinHeight=height};blocks.Children.Add(holder);
                _=LoadImage(image,holder,block.Image,Math.Clamp(block.ImageWidth,1,1200),ticket);continue;
            }
            var text=Typography.Text("",block.Kind=="heading"?"title":"reading",zoom);text.HorizontalAlignment=HorizontalAlignment.Stretch;text.MaxWidth=double.PositiveInfinity;
            text.TextAlignment=block.Alignment switch{"center"=>TextAlignment.Center,"right"=>TextAlignment.Right,"justify"=>TextAlignment.Justify,_=>TextAlignment.Left};
            text.Inlines??=new InlineCollection();if(block.Kind=="list")text.Inlines.Add(new Run("• "));
            for(var si=0;si<spans.Length;si++){
                var span=spans[si];
                // Optical separation after italic overhang. One display character
                // replaces one source space: source, search and locators stay intact.
                var value=span.Text;
                if(value==" "&&si>0&&si+1<spans.Length&&spans[si-1].Emphasis&&!spans[si+1].Emphasis)value="\u2002";
                var run=new Run(value);if(span.Strong)run.FontWeight=FontWeight.Bold;if(span.Emphasis)run.FontStyle=FontStyle.Italic;
                if(span.Target!=null)run.TextDecorations=TextDecorations.Underline;text.Inlines.Add(run);
            }
            textBlocks.Add((block,text,part.Start,part.Length));blocks.Children.Add(text);
            foreach(var link in spans.Where(s=>s.Target!=null).DistinctBy(s=>s.Target)){
                var target=link.Target!;blocks.Children.Add(Ui.Button("Открыть ссылку: "+(link.Text.Length>80?link.Text[..80]+"…":link.Text),()=>Follow(target),"flat"));
            }
        }
        return new Border{Child=blocks,Background=AppTheme.Brush("surface"),HorizontalAlignment=HorizontalAlignment.Center};
    }
    async Task LoadImage(Image image,ContentControl holder,string key,int width,int ticket){
        bool entered=false;
        try{await imageGate.WaitAsync(stop.Token);entered=true;if(!Current||ticket!=renderRequest)return;var result=await service.ImageAsync(Id,revision,key,stop.Token);if(!Current||ticket!=renderRequest)return;if(!result.Success){holder.Content=Ui.Text("Иллюстрация недоступна.","muted");return;}using var stream=new MemoryStream(result.Value!);var decoded=Bitmap.DecodeToWidth(stream,width);if(!Current||ticket!=renderRequest){decoded.Dispose();return;}bitmaps.Add(decoded);image.Source=decoded;}
        catch(Exception e)when(e is not OutOfMemoryException){if(Current&&ticket==renderRequest)holder.Content=Ui.Text("Не удалось прочитать иллюстрацию.","muted");}
        finally{if(entered)imageGate.Release();}
    }
    ReadingPosition Position(){
        if(restoring&&visiblePosition!=null)return visiblePosition;
        if(page?.Format=="pdf"||scroll==null||textBlocks.Count==0)return new(revision,section,"",Math.Clamp((int)(1000000*(scroll?.Offset.Y??0)/Math.Max(1,pdfHeight)),0,1000000),zoom);
        double top=scroll.Offset.Y;var block=textBlocks.FirstOrDefault(b=>b.Text.TranslatePoint(default,scroll) is {} p&&p.Y+b.Text.Bounds.Height>=0);
        if(block.Text==null)block=textBlocks[^1];var origin=block.Text.TranslatePoint(default,scroll)??default;
        var offset=block.Text.TextLayout.HitTestPoint(new Point(0,Math.Max(0,-origin.Y))).TextPosition;
        return new(revision,section,block.Block.Id,block.Start+Math.Clamp(offset,0,block.Length),zoom);
    }
    void Restore(ReadingPosition? position){
        if(scroll==null||position==null)return;
        if(page?.Format=="pdf"){scroll.Offset=new(0,position.Offset/1000000d*pdfHeight);return;}
        var block=textBlocks.FirstOrDefault(b=>b.Block.Id==position.Anchor&&position.Offset>=b.Start&&(position.Offset<b.Start+b.Length||position.Offset==b.Block.Text.Length&&b.Start+b.Length==b.Block.Text.Length));if(block.Text==null)return;
        var rect=block.Text.TextLayout.HitTestTextPosition(Math.Clamp(position.Offset-block.Start,0,block.Length));var origin=block.Text.TranslatePoint(default,scroll)??default;scroll.Offset=new(0,scroll.Offset.Y+origin.Y+rect.Y);
    }
    async Task SavePosition(){
        positionTimer.Stop();if(!Current||page==null||restoring)return;var position=Position();if(position==savedPosition)return;
        var result=await service.PositionAsync(Id,position,stop.Token);if(Current&&result.Success)savedPosition=position;else if(Current&&!result.Success)status.Text=result.Error!.Message;
    }
    void Follow(string target){
        if(target.StartsWith("external:",StringComparison.Ordinal)){var address=target[9..];dialog("Открыть ссылку?",Ui.Column(16,Ui.Text(address,"body"),Ui.Button("Открыть браузером системы",()=>{close();external(address);},"primary")));return;}
        if(!target.StartsWith("s:",StringComparison.Ordinal))return;int colon=target.IndexOf(':',2);if(colon<0||!int.TryParse(target[2..colon],out int destination))return;var anchor=Uri.UnescapeDataString(target[(colon+1)..]);Run(()=>Jump(destination,anchor,0));
    }
    async Task Jump(int destination,string anchor,int offset,Guid? version=null,bool remember=true){
        if(remember){if(navigation.Count>=128)navigation.Clear();navigation.Push(Position());}await SavePosition();if(version.HasValue)revision=version.Value;section=destination;await Read(new(revision,section,anchor,offset,zoom));
    }
    int outlinePage;
    void Contents(){
        if(page==null)return;const int count=96;outlinePage=Math.Clamp(outlinePage,0,Math.Max(0,(page.Outline.Count-1)/count));
        var list=Ui.Column(4,page.Outline.Skip(outlinePage*count).Take(count).Select(entry=>(Control)ReaderListButton(entry.Title,()=>FollowPanelLink(()=>Run(()=>Jump(entry.Section,entry.Anchor,0))),entry.Section==section?"active":"flat")).ToArray());
        if(page.Outline.Count>count)list.Children.Add(Ui.Row(Ui.Button("Назад",()=>{outlinePage--;Contents();},"flat"),Ui.Text((outlinePage+1)+" / "+((page.Outline.Count+count-1)/count),"metric"),Ui.Button("Далее",()=>{outlinePage++;Contents();},"flat")));
        PresentReaderPanel("contents","Содержание",list);
    }
    void Search(){
        if(page==null)return;readerSearchStop?.Cancel();var input=new TextBox{Text=readerSearchQuery};AutomationProperties.SetName(input,"Найти в документе");input.TextChanged+=(_,_)=>readerSearchQuery=input.Text??"";var results=new StackPanel{Spacing=8};var feedback=Ui.Text("","status");
        void Hits(){results.Children.Clear();foreach(var hit in readerSearchHits)results.Children.Add(ReaderListButton((hit.Section+1)+" · "+hit.Excerpt,()=>FollowPanelLink(()=>Run(()=>Jump(hit.Section,hit.Anchor,hit.Offset)))));}Hits();
        PresentReaderPanel("search","Поиск",Ui.Column(12,Ui.Text("Текст","label"),input,Ui.Button("Найти",()=>Run(async()=>{
            readerSearchStop?.Cancel();readerSearchStop?.Dispose();readerSearchStop=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);var token=readerSearchStop.Token;int ticket=readerPanelTicket;results.Children.Clear();feedback.Text="Ищем…";var found=await service.SearchAsync(Id,revision,input.Text??"",password,token);if(!Current||ticket!=readerPanelTicket)return;
            if(!found.Success){feedback.Text=found.Error!.Message;return;}feedback.Text=found.Value!.Count==0?"Совпадений нет":"Найдено: "+found.Value.Count+(found.Value.Count==100?" (первые100)":"");
            readerSearchHits=found.Value;Hits();
        }),"primary"),feedback,results));
    }
    void Bookmarks(){
        if(info==null)return;var position=Position();var name=new TextBox{Text="Место "+(section+1)};AutomationProperties.SetName(name,"Название закладки");
        var items=new List<Control>{Ui.Text("Название закладки","label"),name,Ui.Button("Добавить закладку",()=>Run(async()=>{var result=await service.BookmarkAsync(Id,info.Version,new(Guid.NewGuid(),(name.Text??"").Trim(),position),false,stop.Token);if(Current&&Result(result)){info=result.Value;Bookmarks();status.Text="Закладка сохранена.";}}),"primary")};
        foreach(var mark in info.Bookmarks){items.Add(Ui.Column(4,ReaderListButton(mark.Title,()=>FollowPanelLink(()=>Run(()=>Jump(mark.Position.Section,mark.Position.Anchor,mark.Position.Offset,mark.Position.Revision)))),Ui.Button("Удалить закладку",()=>Run(async()=>{var result=await service.BookmarkAsync(Id,info.Version,mark,true,stop.Token);if(Current&&Result(result)){info=result.Value;Bookmarks();}}),"flat")));}
        PresentReaderPanel("bookmarks","Закладки",Ui.Column(12,items.ToArray()));
    }
    void Annotation(string kind){
        if(page?.Format!="pdf"||info==null)return;if(touch&&selected==null){pendingAnnotation=kind;status.Text=kind=="highlight"?"Проведите по фрагменту страницы для выделения.":"Коснитесь страницы, чтобы добавить заметку.";CloseReaderPanel();return;}if(selected is not {} bounds){status.Text="Сначала выделите текст или укажите место на странице.";return;}
        if(touch)selected=null;
        var input=new TextBox{AcceptsReturn=true,MinHeight=80,TextWrapping=TextWrapping.Wrap};AutomationProperties.SetName(input,"Текст комментария");
        var form=Ui.Column(16);if(selectedText.Length>0)form.Children.Add(Ui.Text(selectedText,"reading"));form.Children.Add(Ui.Text("Комментарий","label"));form.Children.Add(input);form.Children.Add(Ui.Button("Сохранить в PDF",()=>Run(()=>Save(new(kind,section,null,input.Text??"",bounds.X,bounds.Y,bounds.Width,bounds.Height))),"primary"));dialog(kind=="highlight"?"Выделение текста":"Заметка",form);
    }
    async Task Save(PdfMutation mutation,bool branch=false){
        if(info==null)return;var result=await service.SavePdfAsync(new(Guid.NewGuid(),info.Version),Id,revision,[mutation],branch,password,stop.Token);
        if(!Current)return;
        if(!Result(result)){
            if(result.Error!.Code=="conflict")dialog("Документ изменился",Ui.Column(16,Ui.Text("Сохраните правки отдельной версией. Обе копии останутся в библиотеке.","body"),Ui.Button("Сохранить отдельную версию",()=>Run(()=>Save(mutation,true)),"primary")));return;
        }
        info=result.Value!;revision=info.Preferred;close();await Read();status.Text="Новая версия PDF сохранена. Исходная версия доступна в истории.";
    }
    void Comments(){
        if(page==null)return;var rows=new List<Control>();foreach(var comment in page.Comments){
            var text=new TextBox{Text=comment.Contents,AcceptsReturn=true,MinHeight=64,TextWrapping=TextWrapping.Wrap};AutomationProperties.SetName(text,"Комментарий PDF");
            var kind=comment.Kind switch{"Text"=>"Заметка","Highlight"=>"Выделение текста","Underline"=>"Подчёркивание","StrikeOut"=>"Зачёркивание","FreeText"=>"Текстовая заметка","Ink"=>"Рисунок",_=>"Комментарий"};
            rows.Add(Ui.Column(8,Ui.Text(kind,"label"),text,Ui.Row(Ui.Button("Сохранить",()=>Run(()=>Save(new("edit",section,comment.Id,text.Text??"")))),Ui.Button("Удалить",()=>Run(()=>Save(new("delete",section,comment.Id,"")))))));
        }PresentReaderPanel("comments","Комментарии",rows.Count==0?Ui.Text("На этой странице пока нет комментариев.","status"):Ui.Column(20,rows.ToArray()));
    }
    void Versions(){
        if(info==null)return;Run(async()=>{
            var result=await service.GetAsync(Id,stop.Token);if(!Current||!Result(result))return;info=result.Value!;
            PresentVersions();
        });
    }
    int versionsPage;
    void PresentVersions(){
            if(info==null)return;const int count=64;versionsPage=Math.Clamp(versionsPage,0,Math.Max(0,(info.Revisions.Count-1)/count));var rows=new List<Control>{Ui.Text(info.Heads.Count>1?"Есть параллельные версии. Сравните их и выберите нужную; история останется.":"Предыдущие версии сохраняются.","muted")};
            foreach(var version in info.Revisions.OrderByDescending(r=>r.Created).Skip(versionsPage*count).Take(count)){
                var actions=new List<Control>{Ui.Button("Открыть",()=>{close();Run(()=>Jump(0,"",0,version.Id));})};
                if(version.Available&&version.Id!=info.Preferred)actions.Add(Ui.Button("Сделать основной",()=>Run(()=>Prefer(version.Id,false))));
                if(version.Available&&info.Heads.Count>1)actions.Add(Ui.Button("Принять эту версию",()=>Run(()=>Prefer(version.Id,true))));
                rows.Add(Ui.Column(8,Ui.Text(version.Created.ToLocalTime().ToString("g")+(version.Id==info.Preferred?" · Основная":"")+(info.Heads.Contains(version.Id)?" · Текущая":""),"label"),Ui.Text(version.Sha256[..16]+(version.Available?"":" · Файл ожидает передачи"),"small"),Ui.Row(actions.ToArray())));
            }
            if(info.Revisions.Count>count)rows.Add(Ui.Row(Ui.Button("Назад",()=>{versionsPage--;PresentVersions();},"flat"),Ui.Text((versionsPage+1)+" / "+((info.Revisions.Count+count-1)/count),"metric"),Ui.Button("Далее",()=>{versionsPage++;PresentVersions();},"flat")));
            PresentReaderPanel("versions","Версии",Ui.Column(20,rows.ToArray()));
    }
    async Task Prefer(Guid id,bool resolve){
        if(info==null)return;var result=await service.PreferAsync(Id,info.Version,id,resolve,stop.Token);if(!Current||!Result(result))return;info=result.Value!;revision=info.Preferred;section=0;close();await Read();
    }
    readonly object disposalGate=new();Task? disposal;
    public ValueTask DisposeAsync(){lock(disposalGate)return new(disposal??=DisposeScheduled());}
    async Task DisposeScheduled(){if(Dispatcher.UIThread.CheckAccess())await DisposeCore();else await Dispatcher.UIThread.InvokeAsync(DisposeCore);}
    async Task DisposeCore(){
        if(disposed)return;
        // Save before cancellation when the scope is still active; shutdown stops
        // scopes first, so positions are also written continuously while reading.
        if(scope.IsCurrent)try{await SavePosition();}catch(OperationCanceledException){}
        disposed=true;request++;renderRequest++;password=null;positionTimer.Stop();layoutTimer.Stop();stop.Cancel();
        DisposeImages();pdfBitmap?.Dispose();pdfBitmap=null;bitmapRaster=null;readerSearchStop?.Cancel();readerSearchStop?.Dispose();
        stop.Dispose();
    }
}
