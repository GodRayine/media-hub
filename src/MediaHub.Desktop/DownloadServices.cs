using Avalonia.Controls;
using Avalonia.Threading;
using MediaHub.Application.Contracts;
namespace MediaHub.Desktop;

public sealed partial class ShellWindow {
    MediaHub.Infrastructure.Downloads.DownloadManager? downloads;
    MediaHub.Infrastructure.MediaDirectory? mediaDirectory;
    async ValueTask<Result<RootInfo>> PickDownloadRootAsync(IManagedCapabilityScope scope,CancellationToken cancellation){
        if(!Dispatcher.UIThread.CheckAccess())throw new InvalidOperationException("Folder selection requires UI dispatcher");
        if(downloads==null)return Result<RootInfo>.Fail("unsupported","Профиль загрузок ещё не открыт.");
        var completion=new TaskCompletionSource<Result<RootInfo>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var initial=mediaDirectory==null?null:await mediaDirectory.DownloadTargetAsync(null,cancellation);
        if(!scope.IsCurrent||cancellation.IsCancellationRequested)return Result<RootInfo>.Fail("cancelled","Выбор папки отменён.");
        var input=new TextBox{Text=initial?.Value?.DisplayName??mediaDirectory?.RootPath??Path.Combine(AppContext.BaseDirectory,"Media")};Avalonia.Automation.AutomationProperties.SetName(input,"Путь папки загрузки");
        var listing=new StackPanel{Spacing=8};var error=Ui.Text("","error");
        void Read(){listing.Children.Clear();error.Text="";try{
            var path=Path.GetFullPath(input.Text??"");if(Directory.GetParent(path) is {} parent)listing.Children.Add(Ui.Button("На уровень вверх",()=>{input.Text=parent.FullName;Read();}));
            foreach(var dir in Directory.EnumerateDirectories(path).Order().Take(100)){var name=dir;listing.Children.Add(Ui.Button(Path.GetFileName(dir),()=>{input.Text=name;Read();},"flat"));}
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException){error.Text="Не удалось открыть папку. Проверьте путь и доступ.";}}
        var choose=Ui.Button("Выбрать эту папку",()=>_ = GuardAsync(async()=>{
            try{var root=await downloads.RegisterRootAsync(input.Text??"");completion.TrySetResult(Result<RootInfo>.Ok(root));CloseOverlay();}
            catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException){error.Text="Папка недоступна. Выберите существующую папку без ссылок.";}
        }),"primary");
        Read();ShowOverlay("Папка загрузки",Ui.Column(16,Ui.Text("Выберите существующую папку или введите её полный путь.","muted"),input,Ui.Button("Открыть папку",Read),error,listing,choose),"Отмена","primary");
        overlayClosed=()=>completion.TrySetResult(Result<RootInfo>.Fail("cancelled","Выбор папки отменён."));
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(scope.Stopping,cancellation);
        using var registration=linked.Token.Register(()=>Dispatcher.UIThread.Post(()=>{completion.TrySetResult(Result<RootInfo>.Fail("cancelled","Выбор папки отменён."));CloseOverlay();}));
        return await completion.Task;
    }
}
