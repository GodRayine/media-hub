using System.Text.Json;
using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
using static MediaHub.Extensibility.V;
namespace GeneratedExtension;

public sealed partial class Extension {
    DeviceWorkspaceState? state;DeviceRoot[] roots=[];DeviceFilePage? files;DeviceJob[] jobs=[];DeviceConflict[] conflicts=[];
    bool busy,polling,loaded;long generation=-1;string error="",loadedFiles="",loadedJobs="";Guid selected;
    CancellationTokenSource? operation;
    long copyReceived,copyTotal;
    IPeerContext? Context(IExtensionContext c){
        if(c is not IPeerContext p||p.Peers==null)return null;
        if(generation!=p.Scope.Generation){generation=p.Scope.Generation;state=null;loaded=false;busy=polling=pendingLoaded=false;pending=null;pendingControl=null;loadedFiles=loadedJobs="";roots=[];files=null;jobs=[];error="";}
        if(!loaded&&!busy)Run(p,async ct=>{state=Value(await p.Peers.ReadAsync(ct));loaded=true;});
        if(!polling){polling=true;_ =p.Scope.RunAsync(async ct=>{
            while(!ct.IsCancellationRequested){await Task.Delay(5000,ct);if(busy||p is not IDownloadExtensionContext page||page.CurrentPage is not (Home or Detail))continue;var result=await p.Peers.ReadAsync(ct);if(result.Success)p.Post(()=>{state=result.Value;p.Refresh();});}
        });}
        return p;
    }
    static T Value<T>(Result<T> result)=>result.Success?result.Value!:throw new UiFailure(result.Error!);
    sealed class UiFailure(Fault fault):Exception {internal readonly Fault Fault=fault;}
    void Run(IPeerContext c,Func<CancellationToken,Task> work,Action? finished=null,Action? failed=null){
        if(busy)return;busy=true;error="";copyReceived=copyTotal=0;var cancel=CancellationTokenSource.CreateLinkedTokenSource(c.Scope.Stopping);operation=cancel;c.Refresh();
        _=c.Scope.RunAsync(async stop=>{
            using var owned=cancel;
            try{await work(cancel.Token);c.Post(()=>finished?.Invoke());}
            catch(UiFailure e){c.Post(()=>error=e.Fault.Message);}
            catch(OperationCanceledException){c.Post(()=>error="Действие отменено. Повторный запуск продолжит незавершённое копирование.");}
            catch(Exception e)when(e is not OutOfMemoryException){c.Post(()=>error="Не удалось выполнить действие. Повторите попытку.");}
            finally{operation=null;c.Post(()=>{busy=false;if(error.Length>0)failed?.Invoke();c.Refresh();});}
        });
    }
    void CancelOperation(){try{operation?.Cancel();}catch(ObjectDisposedException){}}
    ViewNode Feedback()=>busy?Column(copyTotal>0?Progress(100d*copyReceived/copyTotal,"Копирование · "+Size(copyReceived.ToString())+" / "+Size(copyTotal.ToString())):Text("Выполняем действие…","status"),Button("Отменить действие",CancelOperation)):error.Length>0?Text(error,"error"):Column();
    void Reload(IPeerContext c)=>Run(c,async ct=>{state=Value(await c.Peers!.ReadAsync(ct));loaded=true;});
    static string PairState(DeviceEntry d)=>d.State switch{"trusted"=>d.Exchange switch{"current"=>"Синхронизировано","syncing"=>"Обмениваемся изменениями…","unknown"=>"Связь настроена",_=>"Сейчас недоступно"},"revoked"=>"Связь отозвана",_=>d.Expires<=DateTimeOffset.UtcNow?"Приглашение истекло":d.LocalConfirmed?"Ожидаем подтверждение другого устройства":"Нужно подтвердить права"};
    ViewNode Page(IExtensionContext context){
        var c=Context(context);if(c==null)return Text("Связь устройств недоступна.","status");
        var items=new List<ViewNode>{Text("Устройства","h1"),Feedback()};
        if(state==null){items.Add(Text("Открываем домашнюю сеть…","status"));return Column(items.ToArray());}
        if(state.Status.Length>0)items.Add(Text(state.Status,"muted"));
        items.Add(Button("Подключить устройство",()=>Connect(c),"primary",state.Available&&!busy));
        if(!state.Available)items.Add(Button("Повторить подключение",()=>Reload(c),enabled:!busy));
        if(state.Devices.Length==0)items.Add(Text("Подключённых устройств пока нет.","muted"));
        foreach(var peer in state.Devices.Where(d=>d.State!="revoked")){
            var d=peer;items.Add(Frame(Text(d.Name,"section"),Text(PairState(d),"status"),Button(d.State=="trusted"?"Открыть устройство":"Проверить привязку",()=>c.Navigate(Detail,new Dictionary<string,string>{{"peer",d.Id.ToString()}}),enabled:!busy)));
        }
        if(state.Nearby.Length>0)items.Add(Column(Text("В этой сети","section"),Text("Подключайте только свои устройства. Для привязки нужно приглашение с другого устройства.","muted"),Column(state.Nearby.Select(d=>Text(d.Name,"body")).ToArray())));
        items.Add(Button("Изменения и конфликты",()=>{conflicts=[];Run(c,async ct=>conflicts=Value(await c.Peers!.ConflictsAsync(ct)),()=>c.Navigate(Conflicts));},"flat",!busy));
        return Clean(Column(items.ToArray()));
    }
    static ViewNode Clean(ViewNode node)=>node with{Children=node.Children.Where(n=>!(n.Kind==ViewKind.Column&&n.Children.Count==0)).Select(Clean).ToArray()};
    void Connect(IPeerContext c){
        c.ShowDialog("Подключить устройство",Column(Text("Оба устройства должны находиться в одной домашней сети.","muted"),
            Button("Создать приглашение",()=>{c.CloseDialog();Run(c,async ct=>{var invitation=Value(await c.Peers!.InviteAsync(ct));c.Post(()=>ShowInvitation(c,invitation));});},"primary"),
            Button("У меня есть приглашение",()=>AcceptInvitation(c)),Button("Отмена",c.CloseDialog)));
    }
    void ShowInvitation(IPeerContext c,DeviceInvitation invitation){
        c.ShowDialog("Приглашение устройства",Column(Text("Откройте «Устройства» на втором устройстве и вставьте это приглашение. Оно действует две минуты.","muted"),
            Input("Полное приглашение",invitation.Value,_=>{}),Text("После отправки подтвердите права на обоих устройствах.","body"),
            Button("Проверить подключение",()=>{c.CloseDialog();Reload(c);},"primary"),Button("Отменить приглашение",()=>{c.CloseDialog();Run(c,async ct=>{Value(await c.Peers!.CancelInvitationAsync(ct));});})));
    }
    void AcceptInvitation(IPeerContext c){
        string value="";var editor=new PermissionsEditor(DevicePermissions.None,state?.OwnRoots??[]);
        void Show()=>c.ShowDialog("Принять приглашение",Clean(Column(error.Length>0?Text(error,"error"):Column(),Input("Приглашение mhpair1:",value,v=>value=v),Text("Выберите, что это устройство разрешит другому. Права можно изменить после привязки.","muted"),editor.View(Show),
            Button("Отправить запрос",()=>{c.CloseDialog();Run(c,async ct=>{selected=Value(await c.Peers!.ClaimAsync(value,editor.Value,ct));state=Value(await c.Peers.ReadAsync(ct));},()=>c.Navigate(Detail,new Dictionary<string,string>{{"peer",selected.ToString()}}),Show);},"primary"),Button("Отмена",c.CloseDialog))));
        Show();
    }
    DeviceEntry? Peer(IExtensionContext c)=>Guid.TryParse(c.Arguments.GetValueOrDefault("peer"),out var id)?state?.Devices.FirstOrDefault(d=>d.Id==id):null;
    ViewNode DevicePage(IExtensionContext context){
        var c=Context(context);if(c==null)return Text("Связь устройств недоступна.");var peer=Peer(c);
        if(peer==null)return Column(Text("Устройство недоступно.","status"),Button("К устройствам",()=>c.Navigate(Home)),Feedback());
        var d=peer;var items=new List<ViewNode>{Button("К устройствам",()=>c.Navigate(Home),"flat"),Text(d.Name,"h1"),Text(PairState(d),"status"),Feedback()};
        if(d.State=="pending-finalization"){
            items.Add(Text("Сверьте название устройства и подтвердите доступ с обеих сторон.","muted"));
            items.Add(Text("Это устройство разрешает: "+Describe(d.Granted),"body"));items.Add(Text("Другое устройство разрешает: "+Describe(d.Received),"body"));
            if(!d.LocalConfirmed)items.Add(Button("Подтвердить права",()=>Confirm(c,d),"primary",!busy&&(!d.Client||d.RemoteConfirmed)));
            items.Add(Button("Обновить статус",()=>Run(c,async ct=>{Value(await c.Peers!.RefreshClaimAsync(d.Id,ct));state=Value(await c.Peers.ReadAsync(ct));}),enabled:!busy));
        }else if(d.State=="trusted"){
            items.Add(Row(Button("Файлы",()=>{loadedFiles="";roots=[];files=null;c.Navigate(Files,new Dictionary<string,string>{{"peer",d.Id.ToString()}});},"primary",!busy),Button("Загрузки",()=>{loadedJobs="";c.Navigate(Jobs,new Dictionary<string,string>{{"peer",d.Id.ToString()}});},enabled:!busy)));
            items.Add(Button("Синхронизировать сейчас",()=>Run(c,async ct=>{Value(await c.Peers!.ExchangeAsync(d.Id,ct));state=Value(await c.Peers.ReadAsync(ct));}),enabled:!busy));
            items.Add(Button("Права и подключение",()=>Settings(c,d),"flat",!busy));
        }
        items.Add(Button("Отозвать связь",()=>c.ShowDialog("Отозвать связь с «"+d.Name+"»?",Column(Text("Обмен и удалённые команды прекратятся. Полученные ранее локальные файлы сохранятся."),Button("Отозвать связь",()=>{c.CloseDialog();Run(c,async ct=>{Value(await c.Peers!.RevokeAsync(d.Id,ct));state=Value(await c.Peers.ReadAsync(ct));},()=>c.Navigate(Home));},"primary"),Button("Отмена",c.CloseDialog))),"flat",!busy));
        return Clean(Column(items.ToArray()));
    }
    void Confirm(IPeerContext c,DeviceEntry d){
        var editor=new PermissionsEditor(d.Granted,state!.OwnRoots);
        void Show()=>c.ShowDialog("Доступ для «"+d.Name+"»",Column(Text("Другое устройство разрешает: "+Describe(d.Received),"muted"),d.Client?Text("Это устройство разрешает: "+Describe(d.Granted)):editor.View(Show),
            Feedback(),Button("Подтвердить доступ",()=>{c.CloseDialog();Run(c,async ct=>{Value(await c.Peers!.ConfirmAsync(d.Id,d.Client?d.Granted:editor.Value,d.Received,ct));state=Value(await c.Peers.ReadAsync(ct));},failed:Show);},"primary"),Button("Отмена",c.CloseDialog)));
        Show();
    }
    void Settings(IPeerContext c,DeviceEntry d){
        var editor=new PermissionsEditor(d.Granted,state!.OwnRoots);string endpoint=d.Endpoint;bool details=false;
        void Show()=>c.ShowDialog("Доступ и подключение",Clean(Column(editor.View(Show),Button(details?"Скрыть адрес":"Изменить адрес",()=>{details=!details;Show();},"flat"),details?Input("HTTPS-адрес устройства",endpoint,v=>endpoint=v):Column(),
            Text("Отпечаток ключа","label"),Text(d.Fingerprint,"caption"),Feedback(),Button("Сохранить",()=>{c.CloseDialog();Run(c,async ct=>{if(endpoint!=d.Endpoint)Value(await c.Peers!.EndpointAsync(d.Id,endpoint,ct));Value(await c.Peers!.PermissionsAsync(d.Id,editor.Value,ct));state=Value(await c.Peers.ReadAsync(ct));},failed:Show);},"primary"),Button("Отмена",c.CloseDialog))));
        Show();
    }
    static string Describe(DevicePermissions p){var labels=new Dictionary<string,string>{{"progress","позиция просмотра"},{"documents","документы"},{"settings","оформление"},{"sources","ссылки"}};var list=new List<string>();if(p.ReadDatasets.Length>0)list.Add("чтение: "+string.Join(", ",p.ReadDatasets.Select(s=>labels.GetValueOrDefault(s,s))));if(p.WriteDatasets.Length>0)list.Add("изменение: "+string.Join(", ",p.WriteDatasets.Select(s=>labels.GetValueOrDefault(s,s))));if(p.BrowseRoots.Length>0)list.Add("списки папок: "+p.BrowseRoots.Length);if(p.ReadRoots.Length>0)list.Add("чтение файлов: "+p.ReadRoots.Length);if(p.DownloadRead)list.Add("просмотр загрузок");if(p.DownloadControl)list.Add("управление загрузками");return list.Count==0?"доступ не выдан":string.Join("; ",list);}
    sealed class PermissionsEditor {
        readonly HashSet<string> read,write,browse,files;readonly DeviceRoot[] roots;bool downloadRead,downloadControl,advanced;
        internal PermissionsEditor(DevicePermissions p,DeviceRoot[] roots){read=p.ReadDatasets.ToHashSet();write=p.WriteDatasets.ToHashSet();browse=p.BrowseRoots.ToHashSet();files=p.ReadRoots.ToHashSet();downloadRead=p.DownloadRead;downloadControl=p.DownloadControl;this.roots=roots;}
        internal DevicePermissions Value=>new(read.ToArray(),write.ToArray(),browse.ToArray(),files.ToArray(),downloadRead,downloadControl);
        static void Set(HashSet<string> set,string key,bool value){if(value)set.Add(key);else set.Remove(key);}
        internal ViewNode View(Action refresh){
            var nodes=new List<ViewNode>{Text("Синхронизация","section")};
            foreach(var pair in new[]{("progress","Позиция просмотра"),("documents","Документы и пометки"),("settings","Оформление"),("sources","Сохранённые ссылки")}){var (key,label)=pair;nodes.Add(Check(label,read.Contains(key)&&write.Contains(key),v=>{Set(read,key,v);Set(write,key,v);}));}
            nodes.Add(Button(advanced?"Скрыть направления":"Направления обмена",()=>{advanced=!advanced;refresh();},"flat"));
            if(advanced)foreach(var key in new[]{"progress","documents","settings","sources"})nodes.Add(Column(Text(key switch{"progress"=>"Позиция просмотра","documents"=>"Документы","settings"=>"Оформление",_=>"Ссылки"},"label"),Check("Другое устройство читает мои данные",read.Contains(key),v=>Set(read,key,v)),Check("Другое устройство изменяет мои данные",write.Contains(key),v=>Set(write,key,v))));
            nodes.Add(Text("Файлы этого устройства","section"));foreach(var root in roots){var r=root;nodes.Add(Check("Разрешить чтение: "+r.Name,browse.Contains(r.Id)&&files.Contains(r.Id),v=>{Set(browse,r.Id,v);Set(files,r.Id,v);}));}
            nodes.Add(Check("Просмотр моей очереди загрузок",downloadRead,v=>downloadRead=v));nodes.Add(Check("Управление моей очередью загрузок",downloadControl,v=>downloadControl=v));return Column(nodes.ToArray());
        }
    }
}
