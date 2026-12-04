using System.Text;
using System.Text.Json;
using Jint;

namespace MediaHub.Hosting;

public sealed class JsonScript {
    static readonly JsonSerializerOptions ScriptJson=new(){PropertyNamingPolicy=JsonNamingPolicy.CamelCase,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping};
    readonly string source;
    readonly bool reducer;
    public JsonScript(string source,bool reducer=false){if(Encoding.UTF8.GetByteCount(source)>256*1024)throw new PackageException("script-size","Скрипт больше256КиБ.");this.source=source;this.reducer=reducer;}
    public Task<JsonElement> InvokeAsync(string function,object input,CancellationToken ct)=>ScriptProcess.InvokeAsync(source,reducer,function,JsonSerializer.SerializeToElement(input,ScriptJson),ct);
    internal async Task<JsonElement> InvokeLocalAsync(string function,JsonElement input,CancellationToken ct){
        if(function is not ("request" or "parse" or "reduce"))throw new ArgumentException("Unknown script entry");
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(ct);
        string payload=JsonSerializer.Serialize(input,ScriptJson);if(Encoding.UTF8.GetByteCount(payload)>18*1024*1024)throw new PackageException("script-input","Превышен размер входных данных скрипта.");
        return await Task.Run(()=>{
            // Only a JSON string crosses into JS. No CLR objects/delegates,
            // AllowClr, modules, Web/Node APIs, sockets or filesystem globals.
            using var engine=new Engine(o=>{o.Strict().MaxStatements(reducer?100000:1000000).LimitMemory(32L*1024*1024).LimitRecursion(64).TimeoutInterval(TimeSpan.FromMilliseconds(reducer?200:2000)).CancellationToken(limit.Token);o.Constraints.RegexTimeout=TimeSpan.FromMilliseconds(reducer?100:500);o.Constraints.MaxArraySize=1000000;});
            engine.Execute("for (const name of ['Atomics','SharedArrayBuffer','ShadowRealm']) Object.defineProperty(globalThis,name,{value:undefined,writable:false,configurable:false});");
            engine.SetValue("__mediahubInput",payload);
            // Budget user code, not cold JIT/engine setup. The parent still
            // bounds the entire child (including setup) to3/6 seconds.
            limit.CancelAfter(TimeSpan.FromMilliseconds(reducer?200:2000));engine.Execute(source);
            string expression=function switch{"request"=>"JSON.stringify(request(JSON.parse(__mediahubInput)))","parse"=>"JSON.stringify(parse(JSON.parse(__mediahubInput)))",_=>"JSON.stringify(reduce(JSON.parse(__mediahubInput)))"};
            var value=engine.Evaluate(expression);if(!value.IsString())throw new PackageException("script-output","Функция должна вернуть объект JSON.");string text=value.AsString();
            if(Encoding.UTF8.GetByteCount(text)>1024*1024)throw new PackageException("script-output","Результат скрипта больше1МиБ.");
            using var document=JsonDocument.Parse(text,new JsonDocumentOptions{MaxDepth=40});PackageArchive.UniqueJson(document.RootElement);limit.Token.ThrowIfCancellationRequested();return document.RootElement.Clone();
        },limit.Token);
    }
}
