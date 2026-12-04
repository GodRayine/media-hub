using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using MediaHub.Hosting;

namespace MediaHub.Desktop;

public sealed partial class ShellWindow {
    static string KindName(string kind)=>kind switch{"source"=>"Источник","portable-feature"=>"Переносимый модуль",_=>"Доверенный .NET модуль"};
    static string PermissionName(string key){
        var split=key.IndexOf(':');string name=split<0?key:key[..split],scope=split<0?"":key[(split+1)..];
        return (name switch{"LibraryRead"=>"Читать медиатеку","LibraryWrite"=>"Изменять сведения медиатеки","DownloadCreate"=>"Создавать загрузки после выбора файлов","DownloadControl"=>"Управлять очередью загрузок","FileRead"=>"Читать выбранные файлы","FilePlan"=>"Предлагать перенос файлов","FileCommit"=>"Применять подтверждённый перенос","Playback"=>"Воспроизводить видео","DocumentRead"=>"Читать документы","DocumentWrite"=>"Сохранять изменения документов","PeerDiscover"=>"Искать устройства в сети","PeerPair"=>"Запрашивать привязку устройств","PeerControl"=>"Обращаться к разрешённым функциям устройств","SourceHttp"=>"Пользоваться источником","OpenExternalLink"=>"Открывать ссылки системным браузером",_=>name})+(scope is "media" or "documents" or "web" or "lan" or "local" or "import"?"":" · "+scope);
    }
    Control InstalledPackages(){
        var body=Ui.Column(12);
        if(packageError.Length>0)body.Children.Add(Ui.Text(packageError,"error"));
        var add=Ui.Button("Установить из файла",ChoosePackage,"primary");add.IsEnabled=packages!=null&&!extensionBusy;body.Children.Add(add);
        if(packages==null){body.Children.Add(Ui.Text(packageError.Length==0?"Открываем каталог установленных расширений…":"Установка временно недоступна. Встроенные разделы продолжают работать.","supporting"));return body;}
        foreach(var item in packages.Installed){
            var entry=item;var runtime=Registry.Statuses.SingleOrDefault(s=>s.Id==entry.Id);bool matches=packageBoot.TryGetValue(entry.Id,out var activated)&&SameActivation(entry,activated);
            var check=Ui.Check(entry.Name,entry.Enabled);check.IsEnabled=!extensionBusy;AutomationProperties.SetName(check,"Включить: "+entry.Name);
            check.IsCheckedChanged+=(_,_)=>_ =GuardAsync(()=>PackageChangeAsync(entry.Id,async()=>{
                bool enabled=check.IsChecked==true;await packages.SetEnabledAsync(entry.Id,enabled,StopPackageAsync);
                if(enabled&&matches&&runtime!=null&&!Registry.RestartRequired)await Registry.SetEnabledAsync(entry.Id,true);
            }));
            string status=!entry.Enabled?"Отключено · данные сохранены":!matches?"Подготовлено к перезапуску":runtime?.Active==true?"Включено":runtime?.Reason??Registry.Failures.GetValueOrDefault(entry.Id)??entry.Notice??"Будет подключено после перезапуска";
            var actions=new List<Control>{Ui.Button("Разрешения",()=>PackagePermissions(entry)),Ui.Button("Обновить",ChoosePackage)};
            if(entry.Previous!=null)actions.Add(Ui.Button("Откатить",()=>ShowOverlay("Вернуть предыдущую версию?",Ui.Column(12,
                Ui.Text(entry.Name+" · "+entry.Selected.Version+" → "+entry.Previous.Version,"section"),Ui.Text("Вернутся прежняя версия, её разрешения и личные настройки. Медиафайлы и общие документы сохранятся. Изменения применятся после перезапуска.","supporting"),
                Ui.Button("Подготовить откат",()=>{CloseOverlay();_ =GuardAsync(()=>PackageChangeAsync(entry.Id,async()=>{await packages.RollbackAsync(entry.Id,StopPackageAsync);Notify("Откат подготовлен. Перезапустите Media Hub.");}));},"primary")))));
            actions.Add(Ui.Button("Убрать",()=>ShowOverlay("Убрать расширение?",Ui.Column(12,Ui.Text(entry.Name,"section"),Ui.Text("Раздел и функции исчезнут. Личные настройки, медиафайлы и копии пакетов сохранятся для восстановления.","supporting"),
                Ui.Button("Убрать расширение",()=>{CloseOverlay();_ =GuardAsync(()=>PackageChangeAsync(entry.Id,async()=>{await packages.RemoveAsync(entry.Id,StopPackageAsync);Notify("Расширение убрано. Его данные сохранены.");}));})))));
            var actionRow=Ui.Row(actions.ToArray());actionRow.IsEnabled=!extensionBusy;
            body.Children.Add(Ui.Box(Ui.Column(8,check,Ui.Text(KindName(entry.Kind)+" · "+entry.Selected.Version,"caption"),Ui.Text(status,"status"),actionRow)));
        }
        if(packages.Installed.Length>0)body.Children.Add(Ui.Text("Новая версия подключается при следующем запуске. Полностью закройте приложение и откройте его снова.","supporting"));return body;
    }
    void ChoosePackage(){
        if(packages==null||extensionBusy)return;
        string directory=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);var path=new TextBox{Text=directory,HorizontalAlignment=HorizontalAlignment.Stretch};AutomationProperties.SetName(path,"Файл расширения или папка");
        var entries=Ui.Column(4);var feedback=Ui.Text("","error");bool closed=false;long request=0;
        async Task Browse(){
            long ticket=++request;string chosen=path.Text??"";feedback.Text="";
            try{
                var rows=await Task.Run(()=>{
                    string folder=Path.GetFullPath(chosen);if(File.Exists(folder))folder=Path.GetDirectoryName(folder)!;
                    var result=new List<(string Name,string Path,bool Directory)>();if(System.IO.Directory.GetParent(folder) is {} parent)result.Add(("На уровень вверх",parent.FullName,true));
                    foreach(var item in System.IO.Directory.EnumerateFileSystemEntries(folder).Take(256)){if((File.GetAttributes(item)&FileAttributes.ReparsePoint)!=0)continue;bool isDirectory=System.IO.Directory.Exists(item);if(isDirectory||Path.GetExtension(item).ToLowerInvariant() is ".mhfeature" or ".mhsource")result.Add((Path.GetFileName(item),item,isDirectory));}return result;
                });
                if(closed||ticket!=request)return;entries.Children.Clear();foreach(var row in rows){var current=row;entries.Children.Add(Ui.Button(current.Name,()=>{path.Text=current.Path;if(current.Directory)_ =Browse();},"flat"));}
            }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException){if(!closed)feedback.Text="Папка недоступна. Укажите существующий путь.";}
        }
        var preview=Ui.Button("Проверить пакет",()=>_ =GuardAsync(async()=>{
            if(closed)return;string selected=path.Text?.Trim().Trim('"')??"";
            if(!File.Exists(selected)){feedback.Text="Выберите файл .mhfeature или .mhsource.";return;}
            extensionBusy=true;feedback.Text="Проверяем содержимое…";
            try{var proposal=await packages.PreviewAsync(selected);if(closed){await packages.CancelPreviewAsync(proposal.Ticket);return;}CloseOverlay();ShowPackagePreview(proposal);}
            catch(Exception e)when(e is not OutOfMemoryException){if(!closed)feedback.Text=e is PackageException pe?pe.Message:"Пакет не удалось прочитать. Проверьте файл и попробуйте снова.";}
            finally{extensionBusy=false;}
        }),"primary");
        ShowOverlay("Выбрать расширение",Ui.Column(12,Ui.Text("Файл .mhfeature или .mhsource","label"),path,Ui.Button("Открыть папку",()=>_ =Browse()),feedback,preview,entries),"Отмена","primary");
        overlayClosed=()=>{closed=true;request++;};_ =Browse();
    }
    void ShowPackagePreview(PackagePreview preview){
        if(packages==null)return;var manifest=preview.Manifest;var rights=new HashSet<string>(manifest.Permissions.Host.Select(p=>p.Key),StringComparer.Ordinal);var domains=new HashSet<string>(manifest.Permissions.NetworkDomains,StringComparer.Ordinal);
        bool trusted=manifest.Kind!="trusted-feature",submitted=false;var body=Ui.Column(12,Ui.Text(manifest.Name,"section"),Ui.Text(KindName(manifest.Kind)+" · "+(preview.InstalledVersion==null?manifest.Version:preview.InstalledVersion+" → "+manifest.Version),"supporting"));
        if(manifest.Description.Length>0)body.Children.Add(Ui.Text(manifest.Description));body.Children.Add(Ui.Text("Автор: "+(manifest.Publisher.Length>0?manifest.Publisher:"не указан")+" · "+manifest.License,"caption"));
        body.Children.Add(Ui.Text("Автор указан самим пакетом. SHA-256 идентифицирует содержимое и не подтверждает личность автора.","supporting"));body.Children.Add(Ui.Text("SHA-256 · "+preview.Digest,"caption"));
        var controls=Ui.Column(8);foreach(var permission in manifest.Permissions.Host){var key=permission.Key;var check=Ui.Check(PermissionName(key),true);check.IsCheckedChanged+=(_,_)=>{if(check.IsChecked==true)rights.Add(key);else rights.Remove(key);};controls.Children.Add(check);}
        foreach(var domain in manifest.Permissions.NetworkDomains){var host=domain;var check=Ui.Check("HTTPS: "+host,true);check.IsCheckedChanged+=(_,_)=>{if(check.IsChecked==true)domains.Add(host);else domains.Remove(host);};controls.Children.Add(check);}
        if(controls.Children.Count>0){body.Children.Add(Ui.Text("Доступ к сервисам","section"));body.Children.Add(controls);}
        if(preview.InstalledVersion!=null&&(preview.NewHostPermissions.Length>0||preview.NewNetworkDomains.Length>0))body.Children.Add(Ui.Text("В этой версии появились новые разрешения. Проверьте список перед установкой.","status"));
        Button? install=null;
        if(manifest.Kind=="trusted-feature"){
            body.Children.Add(Ui.Text(".NET модуль получает полные права процесса: может читать файлы, обращаться к сети и запускать код. Галочки выше управляют API хоста и не изолируют DLL. Устанавливайте только код, которому доверяете.","supporting"));
            var trust=Ui.Check("Доверяю этому точному .NET пакету");trust.IsCheckedChanged+=(_,_)=>{trusted=trust.IsChecked==true;if(install!=null)install.IsEnabled=trusted;};body.Children.Add(trust);
        }
        install=Ui.Button(preview.InstalledVersion==null?"Подготовить установку":"Подготовить обновление",()=>{
            if(extensionBusy||!trusted)return;var consent=new PackageConsent(preview.Digest,manifest.Kind=="trusted-feature",rights.ToArray(),domains.ToArray());submitted=true;CloseOverlay();
            _ =GuardAsync(()=>PackageChangeAsync(manifest.Id,async()=>{try{await packages.InstallAsync(preview.Ticket,consent,StopPackageAsync);Notify("Пакет подготовлен. Полностью закройте Media Hub и откройте его снова.");}finally{await packages.CancelPreviewAsync(preview.Ticket);}}));
        },"primary");install.IsEnabled=trusted;body.Children.Add(install);body.Children.Add(Ui.Text("Пакет проверен без запуска его кода. Отмена сохраняет установленную версию.","supporting"));
        ShowOverlay("Проверенное расширение",body,"Отмена","primary");overlayClosed=()=>{if(!submitted)_ =packages.CancelPreviewAsync(preview.Ticket);};
    }
    void PackagePermissions(InstalledPackage entry){
        if(packages==null)return;PackageManifest manifest;
        try{manifest=packages.Manifest(entry.Id);}catch(Exception e)when(e is not OutOfMemoryException){ShowOverlay("Пакет недоступен",Ui.Text(e is PackageException pe?pe.Message:"Не удалось проверить пакет.","error"));return;}
        var rights=entry.Selected.Consent.Host.ToHashSet(StringComparer.Ordinal);var domains=entry.Selected.Consent.NetworkDomains.ToHashSet(StringComparer.Ordinal);
        var body=Ui.Column(12,Ui.Text(entry.Name,"section"),Ui.Text("После изменения расширение остановится. Новые разрешения применятся при следующем запуске.","supporting"));
        foreach(var permission in manifest.Permissions.Host){var key=permission.Key;var check=Ui.Check(PermissionName(key),rights.Contains(key));check.IsCheckedChanged+=(_,_)=>{if(check.IsChecked==true)rights.Add(key);else rights.Remove(key);};body.Children.Add(check);}
        foreach(var name in manifest.Permissions.NetworkDomains){var host=name;var check=Ui.Check("HTTPS: "+host,domains.Contains(host));check.IsCheckedChanged+=(_,_)=>{if(check.IsChecked==true)domains.Add(host);else domains.Remove(host);};body.Children.Add(check);}
        if(entry.Kind=="trusted-feature")body.Children.Add(Ui.Text("Для .NET это ограничения API хоста; произвольный код DLL по-прежнему имеет права процесса. Чтобы прекратить его работу, отключите расширение и перезапустите приложение.","supporting"));
        body.Children.Add(Ui.Button("Сохранить разрешения",()=>{CloseOverlay();_ =GuardAsync(()=>PackageChangeAsync(entry.Id,async()=>{await packages.SetConsentAsync(entry.Id,new(entry.Selected.Digest,entry.Selected.Consent.TrustedDotnet,rights.ToArray(),domains.ToArray()),StopPackageAsync);Notify("Разрешения сохранены. Перезапустите приложение.");}));},"primary"));
        ShowOverlay("Разрешения расширения",body,"Отмена","primary");
    }
}
