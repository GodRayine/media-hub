using System.Text.Json;
using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;

namespace GeneratedExtension;

public sealed class Extension : IExtension, IFeatureLifecycle {
    IManagedCapabilityScope? scope;
    string saved="", draft="", message="";
    bool busy;

    public void Register(IExtensionRegistrar registrar) {
{{SECTION}}        registrar.AddPage(new("{{ID}}:home", "{{PARENT}}", {{NAME}}, Page));
        registrar.AddNavigation(new("{{ID}}:nav", "{{PARENT}}", "{{ID}}:home", {{NAME}}, 70));
    }

    public async ValueTask StartAsync(ICapabilityScope value, CancellationToken cancellation) {
        scope=(IManagedCapabilityScope)value;
        var json=await scope.State.ReadAsync("note", cancellation);
        saved=json==null?"":JsonSerializer.Deserialize<string>(json)??"";
        draft=saved; message=""; busy=false;
    }

    public ValueTask StopAsync(CancellationToken cancellation) {
        // The host cancels and drains work registered with scope.RunAsync.
        scope=null;
        return ValueTask.CompletedTask;
    }

    ViewNode Page(IExtensionContext context) => Column(
        Text({{NAME}}, "page"),
        Input("Заметка", draft, value=>draft=value) with {Enabled=!busy},
        Row(Button("Сохранить", ()=>Save(context), "primary", !busy),
            Button("Отменить изменения", ()=>{draft=saved;message="Изменения отменены.";context.Refresh();}, enabled:!busy)),
        Text(message, "status"));

    void Save(IExtensionContext context) {
        if(busy || scope==null || context is not ISourceExtensionContext ui) return;
        if(draft.Length>8192) { message="Заметка должна быть не длиннее8192 символов."; context.Refresh(); return; }
        string value=draft;
        var current=scope;
        busy=true; message="Сохраняем…"; context.Refresh();
        _=current.RunAsync(async cancellation=>{
            try {
                await current.State.WriteAsync("note", JsonSerializer.Serialize(value), cancellation);
                ui.Post(()=>{saved=value;message="Заметка сохранена.";});
            }
            catch(OperationCanceledException) { }
            catch(Exception) { ui.Post(()=>message="Не удалось сохранить заметку. Повторите попытку."); }
            finally { ui.Post(()=>{busy=false;context.Refresh();}); }
        });
    }
}
