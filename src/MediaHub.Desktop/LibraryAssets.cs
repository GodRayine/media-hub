using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using MediaHub.Application.Contracts;
namespace MediaHub.Desktop;
public sealed partial class ShellWindow {
    MediaHub.Infrastructure.VideoLibrary? videoLibrary;
    static bool ValidCover(string path){try{using var image=new Bitmap(path);return image.PixelSize.Width>0&&image.PixelSize.Height>0&&(long)image.PixelSize.Width*image.PixelSize.Height<=16000000;}catch(Exception e)when(e is not OutOfMemoryException){return false;}}
    async ValueTask<Result<LibraryVideo>> PickLibraryAssetAsync(IManagedCapabilityScope scope,Guid id,string version,bool relink,CancellationToken cancellation){
        if(!Dispatcher.UIThread.CheckAccess()){
            var pending=new TaskCompletionSource<Result<LibraryVideo>>(TaskCreationOptions.RunContinuationsAsynchronously);using var stop=CancellationTokenSource.CreateLinkedTokenSource(scope.Stopping,cancellation);var token=stop.Token;
            using var registration=token.Register(()=>pending.TrySetResult(Result<LibraryVideo>.Fail("cancelled","Выбор отменён.")));
            Dispatcher.UIThread.Post(async()=>{if(token.IsCancellationRequested||!scope.IsCurrent)return;try{pending.TrySetResult(await PickLibraryAssetAsync(scope,id,version,relink,token));}catch(Exception e)when(e is not OutOfMemoryException){pending.TrySetException(e);}});return await pending.Task;
        }
        if(videoLibrary==null||mediaImports==null)return Result<LibraryVideo>.Fail("unsupported","Каталог ещё не открыт.");
        var completion=new TaskCompletionSource<Result<LibraryVideo>>(TaskCreationOptions.RunContinuationsAsynchronously);using var linked=CancellationTokenSource.CreateLinkedTokenSource(scope.Stopping,cancellation);var selectionToken=linked.Token;
        var input=new TextBox{Text=Environment.GetFolderPath(relink?Environment.SpecialFolder.MyVideos:Environment.SpecialFolder.MyPictures)};Avalonia.Automation.AutomationProperties.SetName(input,relink?"Путь к найденному видео":"Путь к обложке");
        var error=Ui.Text("","error");var list=new StackPanel{Spacing=8};bool closed=false;int ticket=0;
        async Task Read(){
            int current=++ticket;var path=input.Text??"";try{var entries=await Task.Run(()=>{
                var full=Path.GetFullPath(path);if(File.Exists(full))full=Path.GetDirectoryName(full)!;var rows=new List<(string,string)>();if(Directory.GetParent(full) is {} parent)rows.Add(("На уровень вверх",parent.FullName));
                foreach(var file in Directory.EnumerateFileSystemEntries(full).Take(100)){selectionToken.ThrowIfCancellationRequested();if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)continue;var extension=Path.GetExtension(file).ToLowerInvariant();if(Directory.Exists(file)||(relink?MediaHub.Infrastructure.MediaDirectory.IsVideo(file):extension is ".png" or ".jpg" or ".jpeg"))rows.Add((Path.GetFileName(file),file));}return rows;
            });if(closed||ticket!=current)return;list.Children.Clear();error.Text="";foreach(var row in entries)list.Children.Add(Ui.Button(row.Item1,()=>{input.Text=row.Item2;_ = Read();},"flat"));}
            catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or OperationCanceledException){if(!closed&&ticket==current)error.Text="Не удалось открыть папку. Введите существующий путь.";}
        }
        Button? choose=null;choose=Ui.Button(relink?"Связать с видео":"Применить обложку",()=>_ = GuardAsync(async()=>{
            choose!.IsEnabled=false;ticket++;var path=input.Text??"";
            Result<LibraryVideo> result=await Task.Run(async()=>{
                if(relink){var source=await mediaImports.SelectLibraryFileAsync(path,selectionToken);return !source.Success?new Result<LibraryVideo>(null,source.Error):source.Value!.IsDirectory?Result<LibraryVideo>.Fail("invalid-input","Выберите один видеофайл, а не папку."):await videoLibrary.RelinkAsync(id,version,source.Value.Id,selectionToken);}
                return await videoLibrary.ChooseCoverAsync(id,version,path,selectionToken);
            });
            if(closed)return;if(result.Success){completion.TrySetResult(result);CloseOverlay();}else{error.Text=result.Error!.Message;choose.IsEnabled=true;}
        }),"primary");
        ShowOverlay(relink?"Найти видео":"Обложка видео",Ui.Column(16,Ui.Text(relink?"Выберите исходное видео. Содержимое должно совпасть по контрольной сумме.":"Выберите PNG или JPEG до20 МБ и16 млн пикселей. Изображение сохранится в профиле.","muted"),input,Ui.Button("Открыть папку",()=>_ = Read()),error,choose,list),"Отмена","primary");
        overlayClosed=()=>{closed=true;ticket++;linked.Cancel();completion.TrySetResult(Result<LibraryVideo>.Fail("cancelled","Выбор отменён."));};_ = Read();
        using var cancel=selectionToken.Register(()=>Dispatcher.UIThread.Post(()=>{if(!closed)CloseOverlay();}));return await completion.Task;
    }
}
