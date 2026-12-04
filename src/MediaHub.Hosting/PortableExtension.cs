using System.Text;
using System.Text.Json;
using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;

namespace MediaHub.Hosting;

public sealed class PortableExtension(PackageActivation package) : IExtension,IFeatureLifecycle {
    readonly PackageManifest manifest=package.Manifest;
    IManagedCapabilityScope? scope;JsonScript? script;
    JsonElement state,view;long viewVersion,serial;string error="";
    readonly Dictionary<string,object> fields=new(StringComparer.Ordinal);
    CancellationTokenSource? operation;
    string Section=>manifest.Section??manifest.Id+":section";
    public void Register(IExtensionRegistrar r){
        if(manifest.Section==null)r.AddSection(new(Section,manifest.Name,manifest.Icon,70));
        r.AddPage(new(manifest.Id+":home",Section,manifest.Name,Page));r.AddNavigation(new(manifest.Id+":nav",Section,manifest.Id+":home",manifest.Name,70));
    }
    public async ValueTask StartAsync(ICapabilityScope value,CancellationToken ct){
        scope=(IManagedCapabilityScope)value;string? saved=await scope.State.ReadAsync("portable-state",ct);state=saved==null?JsonSerializer.SerializeToElement(new{}):JsonSerializer.Deserialize<JsonElement>(saved);
        script=new(await PackageAssets.ScriptAsync(package,ct),true);
        var result=await script.InvokeAsync("reduce",new{state,@event=new{type="init"},fields=new{},context=new{compact=false,search=""}},ct);
        Validate(result,true);state=result.GetProperty("state").Clone();view=result.GetProperty("view").Clone();viewVersion++;error="";fields.Clear();
    }
    public ValueTask StopAsync(CancellationToken ct){operation?.Cancel();operation?.Dispose();operation=null;scope=null;script=null;serial++;return ValueTask.CompletedTask;}
    JsonElement[] Validate(JsonElement result,bool initial){
        if(result.ValueKind!=JsonValueKind.Object||result.EnumerateObject().Any(p=>p.Name is not ("state" or "view" or "requests"))||!result.TryGetProperty("state",out var nextState)||Encoding.UTF8.GetByteCount(nextState.GetRawText())>65536||!result.TryGetProperty("view",out var nextView))throw new PackageException("portable-result","Нужны state до64КиБ и view, без неизвестных полей.");
        PortableView.Validate(Encoding.UTF8.GetBytes(nextView.GetRawText()));int images=0;
        void Check(JsonElement node){
            string kind=node.GetProperty("kind").GetString()!;
            if(node.TryGetProperty("event",out var e)&&!e.GetString()!.StartsWith(manifest.Id+":",StringComparison.Ordinal))throw new PackageException("portable-event","Событие должно принадлежать namespace расширения.");
            if(kind is "button" or "input" or "select" or "check"){
                if(!node.TryGetProperty("text",out var text)||string.IsNullOrWhiteSpace(text.GetString())||!node.TryGetProperty("event",out _))throw new PackageException("portable-control","Интерактивному элементу нужны видимая подпись и event.");
                if(kind=="check"&&(!node.TryGetProperty("value",out var v)||!bool.TryParse(v.GetString(),out _)))throw new PackageException("portable-check","Check.value должен быть строкой true или false.");
                if(kind=="select"&&(!node.TryGetProperty("options",out var options)||!node.TryGetProperty("value",out var selected)||options.GetArrayLength()>0&&!options.EnumerateArray().Any(o=>o.GetString()==selected.GetString())))throw new PackageException("portable-select","Select.value должен соответствовать options.");
            }
            if(kind=="image"&&(!manifest.Assets.ContainsKey(node.GetProperty("value").GetString()!)||++images>8))throw new PackageException("portable-image","Нужен объявленный asset; на странице не более8 изображений.");
            if(node.TryGetProperty("children",out var children))foreach(var child in children.EnumerateArray())Check(child);
        }
        Check(nextView.GetProperty("root"));
        JsonElement[] requests=[];
        if(result.TryGetProperty("requests",out var list)){
            if(list.ValueKind!=JsonValueKind.Array||list.GetArrayLength()>8)throw new PackageException("portable-requests","Допускается не больше8 запросов интерфейса.");requests=list.EnumerateArray().ToArray();
        }
        if(initial&&requests.Length>0)throw new PackageException("portable-init-effects","Начальный render не может выполнять действия.");
        var ids=new HashSet<string>();foreach(var request in requests){
            if(request.ValueKind!=JsonValueKind.Object||!request.TryGetProperty("id",out var id)||id.ValueKind!=JsonValueKind.String||id.GetString() is not {Length:>0 and <=128} value||!ids.Add(value)||!request.TryGetProperty("kind",out var kind)||kind.GetString() is not ("notify" or "openExternal")||request.EnumerateObject().Any(p=>p.Name is not ("id" or "kind" or "text" or "address")))throw new PackageException("portable-request","Неизвестный или повторный запрос интерфейса.");
            if(kind.GetString()=="notify"&&(!request.TryGetProperty("text",out var text)||text.ValueKind!=JsonValueKind.String||text.GetString()!.Length>512))throw new PackageException("portable-notify","Сообщение должно быть строкой до512 символов.");
            if(kind.GetString()=="openExternal"&&(!request.TryGetProperty("address",out var address)||address.ValueKind!=JsonValueKind.String||!WebAddress.TryNormalize(address.GetString()!,out _)))throw new PackageException("portable-link","Разрешены только HTTP/HTTPS ссылки.");
        }
        return requests;
    }
    ViewNode Page(IExtensionContext context){
        if(context is not ISourceExtensionContext c||scope==null||script==null)return Text("Переносимое расширение ещё не запущено.","status");
        long version=viewVersion;
        ViewNode Convert(JsonElement node){
            string kind=node.GetProperty("kind").GetString()!,id=node.GetProperty("id").GetString()!;
            string S(string key,string fallback="")=>node.TryGetProperty(key,out var v)?v.GetString()??fallback:fallback;
            bool enabled=!node.TryGetProperty("enabled",out var disabled)||disabled.GetBoolean();
            string value=S("value");ViewNode[] children=node.TryGetProperty("children",out var child)?child.EnumerateArray().Select(Convert).ToArray():[];
            void Event(object v,string type)=>Dispatch(c,version,id,S("event"),v,type,enabled);
            return (kind switch{
                "column"=>Column(children),"row"=>Row(children),"frame"=>Frame(children),"grid"=>Grid(node.TryGetProperty("columns",out var columns)?columns.GetInt32():1,children),
                "text"=>Text(S("text"),S("role","body")),"image"=>Image("extension:"+value,S("text"),180),
                "button"=>Button(S("text"),()=>Event("","click"),S("style","secondary"),enabled),
                "input"=>Input(S("text"),value,v=>Event(v,"change")),
                "select"=>Select(S("text"),node.GetProperty("options").EnumerateArray().Select(o=>o.GetString()!).ToArray(),value,v=>Event(v,"change")),
                "check"=>Check(S("text"),bool.Parse(value),v=>Event(v,"change")),
                "progress"=>Progress(node.TryGetProperty("number",out var number)?number.GetDouble():0,S("text")),
                "rule"=>new ViewNode(ViewKind.Rule),_=>throw new PackageException("portable-kind","Неизвестный элемент.")
            }) with{Enabled=enabled};
        }
        var body=Convert(view.GetProperty("root"));return error.Length==0?body:Column(body,Text(error,"error"));
    }
    void Dispatch(ISourceExtensionContext c,long version,string node,string eventId,object value,string type,bool enabled){
        if(!enabled||scope==null||script==null||!scope.IsCurrent||c.Scope.Generation!=scope.Generation||version!=viewVersion)return;
        if(value is string text&&Encoding.UTF8.GetByteCount(text)>8192){error="Значение поля больше8192 байт.";c.Refresh();return;}
        if(type=="change")fields[node]=value;
        operation?.Cancel();var own=CancellationTokenSource.CreateLinkedTokenSource(scope.Stopping);operation=own;long request=++serial;
        var currentScript=script;var currentScope=scope;var capturedState=state.Clone();var capturedFields=fields.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal);
        var evt=new{type,nodeId=node,eventId,value,requestId=Guid.NewGuid().ToString("N"),viewVersion=version.ToString()};
        _=currentScope.RunAsync(async _=>{
            using(own)try{
                if(type=="change")await Task.Delay(120,own.Token);
                var result=await currentScript.InvokeAsync("reduce",new{state=capturedState,@event=evt,fields=capturedFields,context=new{compact=c.Compact,search=c.Search}},own.Token);var requests=Validate(result,false);
                if(type!="click"&&requests.Length>0)throw new PackageException("portable-user-action","Внешние действия разрешены только после нажатия кнопки.");
                foreach(var external in requests.Where(r=>r.GetProperty("kind").GetString()=="openExternal"))if(c is not IExternalLinkContext||!currentScope.Allows(new(Right.OpenExternalLink,"web")))throw new PackageException("permission-denied","Нет разрешения открывать внешние ссылки.");
                own.Token.ThrowIfCancellationRequested();if(request!=serial||version!=viewVersion)return;
                await currentScope.State.WriteAsync("portable-state",result.GetProperty("state").GetRawText(),own.Token);
                c.Post(()=>{
                    if(request!=serial||version!=viewVersion||!currentScope.IsCurrent)return;
                    state=result.GetProperty("state").Clone();view=result.GetProperty("view").Clone();viewVersion++;fields.Clear();error="";
                    foreach(var effect in requests){if(effect.GetProperty("kind").GetString()=="notify")c.Notify(effect.GetProperty("text").GetString()!);else ((IExternalLinkContext)c).OpenExternal(effect.GetProperty("address").GetString()!);}
                    c.Refresh();
                });
            }catch(OperationCanceledException){}
            catch(Exception e)when(e is not OutOfMemoryException){c.Post(()=>{if(request==serial){error=e is PackageException pe?pe.Message:"Расширение не смогло обработать действие. Предыдущее содержимое сохранено.";c.Refresh();}});}
            finally{if(ReferenceEquals(operation,own))operation=null;}
        });
    }
}
