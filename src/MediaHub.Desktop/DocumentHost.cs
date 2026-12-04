using Avalonia.Controls;
using Avalonia.Threading;
using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
using MediaHub.Infrastructure;
namespace MediaHub.Desktop;

public sealed partial class ShellWindow {
    DocumentLibrary? documents;DocumentReader? documentReader;ReaderLease? readerLease;long readerGeneration=-1;
    sealed class ReaderLease : IAsyncDisposable { public DocumentReader? Reader;public ValueTask DisposeAsync()=>Reader?.DisposeAsync()??ValueTask.CompletedTask; }
    void DetachReaderForRender(){if(documentReader?.Parent is ContentControl parent&&ReferenceEquals(parent.Content,documentReader))parent.Content=null;}
    internal Control Reader(ViewNode node,IExtensionContext context){
        if(context is not IDocumentContext bridge||bridge.Documents is not {} workspace||!Guid.TryParse(node.Value,out var id))return Ui.Text("Выберите документ в библиотеке.","status");
        if(!bridge.Scope.Allows(new(Right.DocumentRead,"documents")))return Ui.Text("Нет доступа к документам.","error");
        if(documentReader==null||!documentReader.Current||documentReader.Id!=id){
            if(documentReader!=null)_=documentReader.DisposeAsync();
            if(readerLease==null||readerGeneration!=bridge.Scope.Generation){readerGeneration=bridge.Scope.Generation;readerLease=bridge.Scope.Own(new ReaderLease());}
            documentReader=new DocumentReader(id,workspace,bridge.Scope,()=>Navigate("media.documents:home"),
                (title,body)=>ShowOverlay(title,body),()=>CloseOverlay(),address=>{if(context is IExternalLinkContext link)link.OpenExternal(address);},
                (revision,ct)=>ExportDocumentAsync(workspace,id,revision,ct));readerLease.Reader=documentReader;
        }
        documentReader.UpdateTheme();
        return documentReader;
    }
    async Task<Result<bool>> ExportDocumentAsync(IDocumentWorkspace workspace,Guid id,Guid revision,CancellationToken ct){
        var metadata=await workspace.GetAsync(id,ct);if(!metadata.Success)return new(default,metadata.Error);
        var path=new TextBox{Text=Path.Combine(DefaultPickerDirectory(Environment.SpecialFolder.MyDocuments),"document."+metadata.Value!.Format)};Avalonia.Automation.AutomationProperties.SetName(path,"Сохранить копию документа");
        var error=Ui.Text("","error");var completion=new TaskCompletionSource<Result<bool>>(TaskCreationOptions.RunContinuationsAsynchronously);bool closed=false;
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct);
        ShowOverlay("Экспортировать документ",Ui.Column(16,Ui.Text("Куда сохранить копию","label"),path,Ui.Text("Существующие файлы не перезаписываются.","muted"),error,Ui.Button("Сохранить копию",()=>_ =GuardAsync(async()=>{
            if(completion.Task.IsCompleted)return;
            string? writing=null;
            try{
                var target=Path.GetFullPath(path.Text??"");if(Path.GetExtension(target).ToLowerInvariant()!="."+metadata.Value.Format)throw new ArgumentException();
                for(var at=Path.GetDirectoryName(target);at!=null;at=Path.GetDirectoryName(at))if(Directory.Exists(at)&&(File.GetAttributes(at)&FileAttributes.ReparsePoint)!=0)throw new IOException();
                writing=target+"."+Guid.NewGuid().ToString("N")+".partial";
                await using(var stream=new FileStream(writing,FileMode.CreateNew,FileAccess.Write,FileShare.None)){var result=await workspace.ExportAsync(id,revision,stream,stop.Token);if(!result.Success){error.Text=result.Error!.Message;return;}await stream.FlushAsync(stop.Token);stream.Flush(true);}
                stop.Token.ThrowIfCancellationRequested();File.Move(writing,target,false);writing=null;completion.TrySetResult(Result<bool>.Ok(true));CloseOverlay();
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or OperationCanceledException){if(!closed)error.Text="Не удалось сохранить копию. Выберите доступную папку и новое имя файла.";}
            finally{if(writing!=null&&File.Exists(writing))File.Delete(writing);}
        }),"primary")),"Отмена","primary");
        overlayClosed=()=>{closed=true;stop.Cancel();completion.TrySetResult(Result<bool>.Fail("cancelled","Экспорт отменён."));};
        using var registration=ct.Register(()=>Dispatcher.UIThread.Post(()=>{if(!closed)CloseOverlay();}));return await completion.Task;
    }
    async ValueTask<Result<DocumentCandidate>> PickDocumentAsync(IManagedCapabilityScope scope,CancellationToken ct){
        if(!Dispatcher.UIThread.CheckAccess()){
            return await Dispatcher.UIThread.InvokeAsync(()=>PickDocumentAsync(scope,ct).AsTask());
        }
        if(documents==null)return Result<DocumentCandidate>.Fail("unavailable","Каталог документов ещё не открыт.");
        var completion=new TaskCompletionSource<Result<DocumentCandidate>>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(scope.Stopping,ct);var token=stop.Token;
        var path=new TextBox{Text=DefaultPickerDirectory(Environment.SpecialFolder.MyDocuments)};Avalonia.Automation.AutomationProperties.SetName(path,"Путь к PDF, EPUB или FB2");
        var listing=new StackPanel{Spacing=4};var error=Ui.Text("","error");bool closed=false;int ticket=0;
        async Task Read(){
            int current=++ticket;listing.Children.Clear();error.Text="Читаем папку…";
            try{
                var input=path.Text??"";var entries=await Task.Run(()=>{
                    token.ThrowIfCancellationRequested();var full=Path.GetFullPath(input);if(File.Exists(full))full=Path.GetDirectoryName(full)!;
                    var rows=new List<(string Name,string Path)>();if(Directory.GetParent(full) is {} parent)rows.Add(("На уровень вверх",parent.FullName));
                    foreach(var file in Directory.EnumerateFileSystemEntries(full).Take(256)){token.ThrowIfCancellationRequested();if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)continue;if(Directory.Exists(file)||Path.GetExtension(file).ToLowerInvariant() is ".pdf" or ".epub" or ".fb2")rows.Add((Path.GetFileName(file),file));}return rows;
                },token);
                if(closed||ticket!=current)return;error.Text="";foreach(var row in entries)listing.Children.Add(Ui.Button(row.Name,()=>{path.Text=row.Path;_ = Read();},"flat"));
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or OperationCanceledException){if(!closed&&ticket==current)error.Text="Папка недоступна. Укажите существующий путь.";}
        }
        Button? choose=null;choose=Ui.Button("Подготовить импорт",()=>_ =GuardAsync(async()=>{
            choose!.IsEnabled=false;ticket++;error.Text="Подготавливаем документ…";
            try{
                var source=Path.GetFullPath(path.Text??"");if((File.GetAttributes(source)&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked document");
                await using var stream=new FileStream(source,FileMode.Open,FileAccess.Read,FileShare.Read,65536,FileOptions.Asynchronous);
                var result=await documents.StageImportAsync(Path.GetFileName(source),stream,token);if(closed)return;
                if(!scope.IsCurrent||token.IsCancellationRequested){CloseOverlay();return;}
                if(result.Success){completion.TrySetResult(result);CloseOverlay();}else error.Text=result.Error!.Message;
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or OperationCanceledException){if(!closed)error.Text="Не удалось прочитать файл. Выберите доступный PDF, EPUB или FB2 до128МБ.";}
            finally{if(!closed)choose.IsEnabled=true;}
        }),"primary");
        ShowOverlay("Добавить документ",Ui.Column(16,Ui.Text("Файл","label"),path,Ui.Button("Открыть папку",()=>_ =Read()),error,choose,listing),"Отмена","primary");
        overlayClosed=()=>{closed=true;ticket++;stop.Cancel();completion.TrySetResult(Result<DocumentCandidate>.Fail("cancelled","Выбор документа отменён."));};
        using var registration=token.Register(()=>Dispatcher.UIThread.Post(()=>{if(!closed)CloseOverlay();}));_ = Read();return await completion.Task;
    }
}
