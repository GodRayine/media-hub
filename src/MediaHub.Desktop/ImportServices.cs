using Avalonia.Controls;
using Avalonia.Threading;
using MediaHub.Application.Contracts;
namespace MediaHub.Desktop;

public sealed partial class ShellWindow {
    static string DefaultPickerDirectory(Environment.SpecialFolder folder){var path=Environment.GetFolderPath(folder);return Directory.Exists(path)?path:Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);}

    MediaHub.Infrastructure.LocalMediaImport? mediaImports;
    async ValueTask<Result<ImportSource>> PickImportSourceAsync(IManagedCapabilityScope scope,CancellationToken cancellation){
        if(!Dispatcher.UIThread.CheckAccess()){
            var pending=new TaskCompletionSource<Result<ImportSource>>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var stop=CancellationTokenSource.CreateLinkedTokenSource(scope.Stopping,cancellation);var marshalToken=stop.Token;
            using var marshalRegistration=marshalToken.Register(()=>pending.TrySetResult(Result<ImportSource>.Fail("cancelled","Выбор источника отменён.")));
            Dispatcher.UIThread.Post(async()=>{
                if(marshalToken.IsCancellationRequested||!scope.IsCurrent)return;
                try{pending.TrySetResult(await PickImportSourceAsync(scope,marshalToken));}catch(Exception e)when(e is not OutOfMemoryException){pending.TrySetException(e);}
            });
            return await pending.Task;
        }
        if(mediaImports==null)return Result<ImportSource>.Fail("unsupported","Профиль импорта ещё не открыт.");
        var completion=new TaskCompletionSource<Result<ImportSource>>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(scope.Stopping,cancellation);
        var input=new TextBox{Text=DefaultPickerDirectory(Environment.SpecialFolder.MyVideos)};Avalonia.Automation.AutomationProperties.SetName(input,"Путь к файлу или папке видео");
        var token=linked.Token;
        var error=Ui.Text("","error");var listing=new StackPanel{Spacing=8};int read=0;bool closed=false;
        async Task Read(){
            int ticket=++read;var path=input.Text??"";listing.Children.Clear();error.Text="Читаем папку…";
            try{
                var entries=await Task.Run(()=>{
                    token.ThrowIfCancellationRequested();var full=Path.GetFullPath(path);if(File.Exists(full))full=Path.GetDirectoryName(full)!;
                    var result=new List<(string Label,string Path)>();if(Directory.GetParent(full) is {} parent)result.Add(("На уровень вверх",parent.FullName));
                    foreach(var item in Directory.EnumerateFileSystemEntries(full).Take(100)){token.ThrowIfCancellationRequested();if((File.GetAttributes(item)&FileAttributes.ReparsePoint)!=0)continue;if(Directory.Exists(item)||MediaHub.Infrastructure.MediaDirectory.IsVideo(item))result.Add((Path.GetFileName(item),item));}return result;
                },token);
                if(closed||ticket!=read)return;error.Text="";
                foreach(var entry in entries)listing.Children.Add(Ui.Button(entry.Label,()=>{input.Text=entry.Path;_ = Read();},"flat"));
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or OperationCanceledException){if(!closed&&ticket==read)error.Text="Не удалось открыть папку. Введите существующий путь и повторите попытку.";}
        }
        Button? choose=null;choose=Ui.Button("Выбрать источник",()=>_ = GuardAsync(async()=>{
            choose!.IsEnabled=false;read++;var result=await mediaImports.SelectAsync(input.Text??"",token);if(closed)return;
            if(!scope.IsCurrent||linked.IsCancellationRequested){completion.TrySetResult(Result<ImportSource>.Fail("cancelled","Выбор отменён."));CloseOverlay();return;}
            if(result.Success){completion.TrySetResult(result);CloseOverlay();}else{error.Text=result.Error!.Message;choose.IsEnabled=true;}
        }),"primary");
        ShowOverlay("Источник видео",Ui.Column(16,Ui.Text("Выберите файл или папку с видео. Исходники сохранятся; импортируются только поддерживаемые видеофайлы.","muted"),input,Ui.Button("Открыть папку",()=>_ = Read()),error,choose,listing),"Отмена","primary");
        overlayClosed=()=>{closed=true;read++;linked.Cancel();completion.TrySetResult(Result<ImportSource>.Fail("cancelled","Выбор источника отменён."));};_ = Read();
        using var registration=linked.Token.Register(()=>Dispatcher.UIThread.Post(()=>{if(closed)return;completion.TrySetResult(Result<ImportSource>.Fail("cancelled","Выбор источника отменён."));CloseOverlay();}));
        return await completion.Task;
    }
}
