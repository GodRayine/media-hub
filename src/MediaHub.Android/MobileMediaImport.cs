using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using MediaHub.Application.Contracts;
namespace MediaHub.Android;

sealed partial class MobileView {
    async ValueTask<Result<ImportSource>> PickVideo(IManagedCapabilityScope scope,CancellationToken ct,bool single=false){
        if(!Dispatcher.UIThread.CheckAccess())return await Dispatcher.UIThread.InvokeAsync(()=>PickVideo(scope,ct,single).AsTask());
        if(!scope.Allows(new(Right.FileRead,"import")))return Result<ImportSource>.Fail("permission-denied","Нет доступа к импорту.");
        string? staged=null,folder=null;
        try{
            var files=await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFilePickerAsync(new(){Title="Добавить видео",AllowMultiple=!single,FileTypeFilter=[new("Видео"){Patterns=["*.mp4","*.mkv","*.webm","*.avi","*.mov","*.m4v","*.ts"],MimeTypes=["video/*","application/octet-stream"]}]});
            if(files.Count==0)return Result<ImportSource>.Fail("cancelled","Выбор отменён.");
            if(files.Count>100){foreach(var file in files)file.Dispose();return Result<ImportSource>.Fail("too-many-files","Выберите не более100 видео за один импорт.");}ct.ThrowIfCancellationRequested();
            // SAF URI never crosses the extension boundary. The explicit copy is
            // staged outside Media; the existing import preview/commit stays intact.
            folder=Path.Combine(runtime!.Profile.DirectoryPath,"mobile-import",Guid.NewGuid().ToString("N"));Directory.CreateDirectory(folder);
            string destination=files.Count==1?folder:Path.Combine(folder,"Видео");Directory.CreateDirectory(destination);long bytes=0;
            try{foreach(var file in files){
                var name=Path.GetFileName(file.Name);if(name!=file.Name||!MediaHub.Infrastructure.MediaDirectory.IsVideo(name))throw new InvalidDataException();
                staged=MediaHub.Infrastructure.Downloads.DownloadPaths.Safe(destination,name);await using var input=await file.OpenReadAsync();
                await using var output=new FileStream(staged,FileMode.CreateNew,FileAccess.Write,FileShare.None,1024*1024,true);
                var buffer=new byte[1024*1024];int read;
                while((read=await input.ReadAsync(buffer,ct))>0){bytes=checked(bytes+read);if(bytes>64L*1024*1024*1024)throw new InvalidDataException();if(MediaHub.Infrastructure.Downloads.DownloadPaths.Free(folder)<read+64*1024*1024)throw new IOException("Insufficient space");await output.WriteAsync(buffer.AsMemory(0,read),ct);}
                await output.FlushAsync(ct);output.Flush(true);
            }}finally{foreach(var file in files)file.Dispose();}
            return await runtime.MobileImports.Register(files.Count==1?staged!:destination,ct);
        }catch(OperationCanceledException){if(folder!=null)runtime!.MobileImports.Clean(folder);return Result<ImportSource>.Fail("cancelled","Импорт отменён. Исходный файл сохранён.");}
        catch(Exception e)when(e is not OutOfMemoryException){if(folder!=null)runtime!.MobileImports.Clean(folder);return Result<ImportSource>.Fail("file-unavailable","Не удалось скопировать видео. Проверьте свободное место и доступ к файлу.",true);}
    }
    async ValueTask<Result<LibraryVideo>> PickVideoAsset(IManagedCapabilityScope scope,Guid id,string version,bool relink,CancellationToken ct){
        if(!scope.Allows(new(Right.LibraryWrite,"media")))return Result<LibraryVideo>.Fail("permission-denied","Нет доступа к изменению видео.");
        if(relink){var source=await PickVideo(scope,ct,single:true);if(!source.Success)return new(default,source.Error);return await runtime!.Library.RelinkAsync(id,version,source.Value!.Id,ct);}
        if(!Dispatcher.UIThread.CheckAccess())return await Dispatcher.UIThread.InvokeAsync(()=>PickVideoAsset(scope,id,version,false,ct).AsTask());
        try{
            var files=await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFilePickerAsync(new(){Title="Обложка",AllowMultiple=false,FileTypeFilter=[new("Изображения"){Patterns=["*.png","*.jpg","*.jpeg"],MimeTypes=["image/png","image/jpeg"]}]});
            if(files.Count==0)return Result<LibraryVideo>.Fail("cancelled","Выбор отменён.");using var file=files[0];await using var input=await file.OpenReadAsync();using var bytes=new MemoryStream();var buffer=new byte[65536];int read;
            while((read=await input.ReadAsync(buffer,ct))>0){if(bytes.Length+read>20*1024*1024)throw new InvalidDataException();await bytes.WriteAsync(buffer.AsMemory(0,read),ct);}
            if(!MediaHub.Infrastructure.VideoLibrary.CoverHeader(bytes.ToArray()))throw new InvalidDataException();
            var path=Path.Combine(runtime!.Profile.DirectoryPath,"mobile-cover-"+Guid.NewGuid().ToString("N")+".image");await File.WriteAllBytesAsync(path,bytes.ToArray(),ct);
            try{return await runtime.Library.ChooseCoverAsync(id,version,path,ct);}finally{File.Delete(path);}
        }catch(OperationCanceledException){return Result<LibraryVideo>.Fail("cancelled","Выбор отменён.");}
        catch(Exception e)when(e is not OutOfMemoryException){return Result<LibraryVideo>.Fail("invalid-cover","Не удалось прочитать обложку. Выберите PNG или JPEG до20МБ.");}
    }
}
