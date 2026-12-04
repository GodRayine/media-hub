using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace MediaHub.Hosting;

// CPU/memory constraints are interpreter budgets, not a hard in-process sandbox.
// Desktop executes each pure JSON invocation in an owned child with a separate
// managed heap and a parent-enforced deadline. Crashes/OOM cannot kill the shell.
public static class ScriptProcess {
    public const string WorkerArgument="--mediahub-script-worker";
    sealed record Request(string Source,bool Reducer,string Function,JsonElement Input);
    sealed record Reply(JsonElement? Value,string? Error);
    static readonly SemaphoreSlim Processes=new(4,4);
    static readonly JsonSerializerOptions Wire=new(){Encoder=JavaScriptEncoder.UnsafeRelaxedJsonEscaping,MaxDepth=48};
    static async Task<byte[]> ReadBounded(Stream stream,int maximum,CancellationToken ct){
        using var buffer=new MemoryStream();byte[] chunk=new byte[32768];int n;
        while((n=await stream.ReadAsync(chunk,ct))>0){if(buffer.Length+n>maximum)throw new PackageException("script-wire","Превышен размер сообщения скрипта.");buffer.Write(chunk,0,n);}return buffer.ToArray();
    }
    public static async Task<JsonElement> InvokeAsync(string source,bool reducer,string function,JsonElement input,CancellationToken ct){
        if(OperatingSystem.IsAndroid())throw new PackageException("script-platform","Устанавливаемые скрипты Android пока WIP.");
        await Processes.WaitAsync(ct);Process? process=null;Task<byte[]>? output=null;Task? errors=null;
        try{
            var bytes=JsonSerializer.SerializeToUtf8Bytes(new Request(source,reducer,function,input),Wire);if(bytes.Length>20*1024*1024)throw new PackageException("script-input","Входное сообщение скрипта больше20МиБ.");
            string executable=Environment.ProcessPath??throw new InvalidOperationException("Missing process host");
            var start=new ProcessStartInfo(executable){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
            if(Path.GetFileNameWithoutExtension(executable).Equals("dotnet",StringComparison.OrdinalIgnoreCase))start.ArgumentList.Add(Assembly.GetEntryAssembly()!.Location);
            start.ArgumentList.Add(WorkerArgument);start.Environment["DOTNET_GCHeapHardLimit"]="8000000";start.Environment["COMPlus_GCHeapHardLimit"]="8000000";
            start.Environment["DOTNET_DbgEnableMiniDump"]="0";start.Environment["COMPlus_DbgEnableMiniDump"]="0";start.Environment["DOTNET_EnableDiagnostics"]="0";
            process=new Process{StartInfo=start};process.Start();
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);deadline.CancelAfter(TimeSpan.FromSeconds(reducer?3:6));
            output=ReadBounded(process.StandardOutput.BaseStream,2*1024*1024,deadline.Token);
            // Do not retain potentially sensitive script/body text from a runtime crash.
            errors=Discard(process.StandardError.BaseStream,deadline.Token);
            await process.StandardInput.BaseStream.WriteAsync(bytes,deadline.Token);process.StandardInput.Close();await process.WaitForExitAsync(deadline.Token);await errors;
            var data=await output;if(process.ExitCode!=0)throw new PackageException("script-worker","Скрипт остановлен: превышен лимит ресурсов или произошёл сбой. Остальные разделы доступны.");
            var reply=JsonSerializer.Deserialize<Reply>(data,Wire)??throw new PackageException("script-wire","Не получен результат скрипта.");
            if(reply.Error!=null)throw new PackageException("script-budget","Скрипт не выполнился в пределах API и лимитов: "+reply.Error);
            return reply.Value?.Clone()??throw new PackageException("script-result","Скрипт не вернул JSON.");
        }catch(OperationCanceledException)when(!ct.IsCancellationRequested){throw new PackageException("script-timeout","Скрипт превысил время выполнения и остановлен.");}
        finally{
            if(process!=null){
                try{if(!process.HasExited)process.Kill(true);}catch(InvalidOperationException){}
                // Observe both readers on cancellation/crash as well as success. Killing
                // the owned worker closes its pipes; never leave faulted reader tasks.
                if(output!=null)try{await output;}catch(Exception e)when(e is not OutOfMemoryException){}
                if(errors!=null)try{await errors;}catch(Exception e)when(e is not OutOfMemoryException){}
                process.Dispose();
            }Processes.Release();
        }
    }
    static async Task Discard(Stream stream,CancellationToken ct){byte[] buffer=new byte[4096];while(await stream.ReadAsync(buffer,ct)>0){} }
    public static async Task<int> RunWorkerAsync(){
        Console.InputEncoding=new UTF8Encoding(false);Console.OutputEncoding=new UTF8Encoding(false);
        try{
            var bytes=await ReadBounded(Console.OpenStandardInput(),20*1024*1024,default);var request=JsonSerializer.Deserialize<Request>(bytes,Wire)??throw new InvalidDataException();
            var result=await new JsonScript(request.Source,request.Reducer).InvokeLocalAsync(request.Function,request.Input,default);
            await Console.OpenStandardOutput().WriteAsync(JsonSerializer.SerializeToUtf8Bytes(new Reply(result,null),Wire));return 0;
        }catch(Exception e)when(e is not OutOfMemoryException){
            await Console.OpenStandardOutput().WriteAsync(JsonSerializer.SerializeToUtf8Bytes(new Reply(null,e is PackageException pe?pe.Code:e.GetType().Name),Wire));return 0;
        }
    }
}
