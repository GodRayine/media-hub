using System.Security.Cryptography;
using System.Text.Json;
using MediaHub.Application.Contracts;

namespace MediaHub.Hosting;

public sealed record PackageVersion(string Digest,string Version,PackageConsent Consent,string? StateSnapshot=null);
public sealed record InstalledPackage(string Id,string Name,string Kind,bool Enabled,PackageVersion Selected,PackageVersion? Previous=null,string? RestoreOnBoot=null,string? Notice=null);
public sealed record PackagePreview(Guid Ticket,string Digest,PackageManifest Manifest,string? InstalledVersion,string[] NewHostPermissions,string[] NewNetworkDomains,DateTimeOffset Expires);
public sealed record PackageActivation(InstalledPackage Installed,PackageManifest Manifest,string Directory,IReadOnlyDictionary<string,string> Files);
public sealed record PackageStateServices(Func<string,CancellationToken,Task<byte[]>> Export,Func<string,byte[],CancellationToken,Task> Restore);

// Per-profile immutable code store. A selected version is only loaded on the next
// process start; loaded DLLs are never replaced underneath a running ALC/native worker.
public sealed class ExtensionPackageStore : IDisposable {
    sealed record StoreIndex(int Format,InstalledPackage[] Packages);
    sealed record Ticket(string Path,PackagePreview Preview);
    sealed record BootEntry(string Id,string Digest);
    readonly string root,platform,indexPath;
    readonly FileStream lease;
    readonly SemaphoreSlim gate=new(1,1);
    readonly Dictionary<Guid,Ticket> tickets=[];
    readonly HashSet<string> reserved;
    readonly PackageStateServices? privateState;
    StoreIndex state;
    bool disposed;
    public string? RecoveryNotice {get;private set;}
    public ExtensionPackageStore(string profile,string platform,IEnumerable<string> reservedIds,PackageStateServices? privateState=null){
        root=Path.Combine(Path.GetFullPath(profile),"packages");this.platform=platform;this.privateState=privateState;reserved=reservedIds.ToHashSet(StringComparer.Ordinal);
        PackageArchive.NoLinks(root);Directory.CreateDirectory(root);indexPath=Path.Combine(root,"index.json");
        lease=new(Path.Combine(root,"store.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        try{state=File.Exists(indexPath)?Read<StoreIndex>(indexPath,1024*1024):new(1,[]);ValidateIndex(state);}
        catch{lease.Dispose();throw;}
    }
    public InstalledPackage[] Installed=>state.Packages.Select(Clone).ToArray();
    static InstalledPackage Clone(InstalledPackage package)=>package with{Selected=Copy(package.Selected),Previous=package.Previous is {} prior?Copy(prior):null};
    static PackageVersion Copy(PackageVersion v)=>v with{Consent=v.Consent with{Host=v.Consent.Host.ToArray(),NetworkDomains=v.Consent.NetworkDomains.ToArray()}};
    string VersionDirectory(string id,string digest)=>TrustedExtensionLoader.Contained(root,"versions/"+id+"/"+digest);
    static bool Hash(string? value)=>value is {Length:64}&&value.All(c=>char.IsAsciiHexDigit(c)&&!char.IsAsciiLetterLower(c));
    void ValidateIndex(StoreIndex index){
        if(index.Format!=1||index.Packages==null||index.Packages.Length>128||index.Packages.Select(p=>p.Id).Distinct().Count()!=index.Packages.Length)throw new PackageException("store-index","Каталог установленных расширений повреждён; исходный файл сохранён.");
        foreach(var p in index.Packages){
            if(p==null||!PackageManifest.IdValid(p.Id)||reserved.Contains(p.Id)||p.Id.StartsWith("media.",StringComparison.Ordinal)||p.Selected==null||!Hash(p.Selected.Digest)||p.Previous!=null&&!Hash(p.Previous.Digest)||p.RestoreOnBoot!=null&&!Hash(p.RestoreOnBoot))throw new PackageException("store-index","Неверная запись каталога расширений; автоматическая перезапись запрещена.");
            foreach(var v in new[]{p.Selected,p.Previous}.OfType<PackageVersion>())if(!System.Version.TryParse(v.Version,out _)||v.Consent==null||v.Consent.Digest!=v.Digest||v.Consent.Host==null||v.Consent.NetworkDomains==null||v.StateSnapshot!=null&&!Hash(v.StateSnapshot))throw new PackageException("store-index","Повреждены версия или согласия пакета.");
        }
    }
    static T Read<T>(string path,int maximum){PackageArchive.NoLinks(path);if(new System.IO.FileInfo(path).Length>maximum)throw new PackageException("store-size","Файл каталога превышает предел.");var bytes=File.ReadAllBytes(path);using(var doc=JsonDocument.Parse(bytes,new JsonDocumentOptions{MaxDepth=32}))PackageArchive.UniqueJson(doc.RootElement);return JsonSerializer.Deserialize<T>(bytes,PackageManifest.Json)??throw new PackageException("store-json","Не удалось прочитать каталог расширений.");}
    static void AtomicJson<T>(string path,T value){
        PackageArchive.NoLinks(path);Directory.CreateDirectory(Path.GetDirectoryName(path)!);string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){JsonSerializer.Serialize(file,value,PackageManifest.Json);file.Flush(true);}File.Move(temp,path,true);}
        finally{if(File.Exists(temp))File.Delete(temp);}
    }
    void Save(StoreIndex next){ValidateIndex(next);AtomicJson(indexPath,next);state=next;}
    void Replace(InstalledPackage package)=>Save(state with{Packages=state.Packages.Where(p=>p.Id!=package.Id).Append(package).OrderBy(p=>p.Id,StringComparer.Ordinal).ToArray()});
    InstalledPackage Find(string id)=>state.Packages.SingleOrDefault(p=>p.Id==id)??throw new PackageException("not-installed","Расширение не установлено.");
    public async Task<PackagePreview> PreviewAsync(string path,CancellationToken ct=default){
        ObjectDisposedException.ThrowIf(disposed,this);var verified=await Task.Run(()=>PackageArchive.VerifyFile(path,platform,ct:ct),ct);
        if(reserved.Contains(verified.Manifest.Id)||verified.Manifest.Id.StartsWith("media.",StringComparison.Ordinal))throw new PackageException("builtin-id","Пространство media.* зарезервировано для встроенных расширений.");
        await gate.WaitAsync(ct);try{
            foreach(var id in tickets.Where(t=>t.Value.Preview.Expires<=DateTimeOffset.UtcNow).Select(t=>t.Key).ToArray())tickets.Remove(id);
            if(tickets.Count>=16)throw new PackageException("preview-quota","Закройте предыдущие предложения установки и повторите выбор.");
            var old=state.Packages.SingleOrDefault(p=>p.Id==verified.Manifest.Id);var consent=old?.Selected.Consent??PackageConsent.None(verified.Digest);
            var preview=new PackagePreview(Guid.NewGuid(),verified.Digest,verified.Manifest,old?.Selected.Version,verified.Manifest.Permissions.Host.Select(p=>p.Key).Except(consent.Host).ToArray(),verified.Manifest.Permissions.NetworkDomains.Except(consent.NetworkDomains).ToArray(),DateTimeOffset.UtcNow.AddMinutes(10));
            tickets.Add(preview.Ticket,new(Path.GetFullPath(path),preview));return preview;
        }finally{gate.Release();}
    }
    public async Task CancelPreviewAsync(Guid ticket){await gate.WaitAsync();try{tickets.Remove(ticket);}finally{gate.Release();}}
    async Task<string?> Snapshot(string id,CancellationToken ct){
        if(privateState==null)return null;var bytes=await privateState.Export(id,ct);if(bytes.Length>4*1024*1024)throw new PackageException("state-quota","Личные настройки расширения больше4МиБ. Обновление не применено.");
        string digest=Convert.ToHexString(SHA256.HashData(bytes));string directory=Path.Combine(root,"state",id);PackageArchive.NoLinks(directory);Directory.CreateDirectory(directory);string path=Path.Combine(directory,digest+".json");
        if(!File.Exists(path)){string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";try{await using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){await file.WriteAsync(bytes,ct);await file.FlushAsync(ct);file.Flush(true);}File.Move(temp,path,false);}finally{if(File.Exists(temp))File.Delete(temp);}}
        return digest;
    }
    public async Task<InstalledPackage> InstallAsync(Guid ticket,PackageConsent consent,Func<string,CancellationToken,Task> stop,CancellationToken ct=default){
        await gate.WaitAsync(ct);string? staging=null;
        try{
            if(!tickets.TryGetValue(ticket,out var t)||t.Preview.Expires<=DateTimeOffset.UtcNow)throw new PackageException("preview-expired","Предложение установки устарело. Выберите пакет заново.");
            consent.Validate(t.Preview.Manifest,t.Preview.Digest);
            // Verify and extract from the same locked file; a changed file does not inherit preview consent.
            staging=Path.Combine(root,"staging",Guid.NewGuid().ToString("N"));PackageArchive.NoLinks(staging);
            var verified=await Task.Run(()=>PackageArchive.VerifyFile(t.Path,platform,staging,ct),ct);
            if(verified.Digest!=t.Preview.Digest||verified.Manifest.Id!=t.Preview.Manifest.Id)throw new PackageException("package-changed","Файл изменился после просмотра. Повторите выбор и подтвердите новый SHA-256.");
            consent.Validate(verified.Manifest,verified.Digest);
            var old=state.Packages.SingleOrDefault(p=>p.Id==verified.Manifest.Id);
            if(old?.Selected.Digest==verified.Digest)throw new PackageException("already-installed","Эта точная версия уже выбрана. Можно изменить её разрешения в менеджере.");
            string versions=Path.Combine(root,"versions",verified.Manifest.Id);PackageArchive.NoLinks(versions);
            if(Directory.Exists(versions)&&Directory.EnumerateDirectories(versions).Count()>=8&&!Directory.Exists(VersionDirectory(verified.Manifest.Id,verified.Digest)))throw new PackageException("version-quota","Сохранено8 версий этого пакета. Удалите ненужные старые копии при закрытом приложении по инструкции разработчика.");
            var drive=new DriveInfo(Path.GetPathRoot(root)!);if(drive.IsReady&&drive.AvailableFreeSpace<16L*1024*1024)throw new PackageException("disk-space","Для безопасного переключения нужно ещё16МиБ свободного места.");
            string destination=VersionDirectory(verified.Manifest.Id,verified.Digest);Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            if(Directory.Exists(destination)){PackageArchive.VerifyDirectory(destination,platform,verified.Manifest.Id);RemoveStaging(staging);staging=null;}
            else{Directory.Move(staging,destination);staging=null;}
            // Code is fully verified before stopping any working module. No package code runs here.
            if(old!=null)await stop(old.Id,ct);
            string? snapshot=old==null?null:await Snapshot(old.Id,ct);
            var next=new InstalledPackage(verified.Manifest.Id,verified.Manifest.Name,verified.Manifest.Kind,old?.Enabled??true,new(verified.Digest,verified.Manifest.Version,consent),old==null?null:old.Selected with{StateSnapshot=snapshot},Notice:"Версия подготовлена. Перезапустите Media Hub, чтобы применить её.");
            Replace(next);tickets.Remove(ticket);return Clone(next);
        }finally{try{if(staging!=null)RemoveStaging(staging);}finally{gate.Release();}}
    }
    void RemoveStaging(string path){
        string parent=Path.Combine(root,"staging");if(Path.GetDirectoryName(Path.GetFullPath(path))!=parent||!Guid.TryParseExact(Path.GetFileName(path),"N",out _))throw new InvalidOperationException("Not an owned staging directory");
        if(Directory.Exists(path)){PackageArchive.NoLinks(path);Directory.Delete(path,true);}
    }
    public async Task<InstalledPackage> RollbackAsync(string id,Func<string,CancellationToken,Task> stop,CancellationToken ct=default){
        await gate.WaitAsync(ct);try{
            var old=Find(id);var prior=old.Previous??throw new PackageException("no-previous","Предыдущая версия отсутствует.");
            PackageArchive.VerifyDirectory(VersionDirectory(id,prior.Digest),platform,id);await stop(id,ct);string? snapshot=await Snapshot(id,ct);
            var next=old with{Selected=prior,Previous=old.Selected with{StateSnapshot=snapshot},RestoreOnBoot=prior.StateSnapshot,Notice="Откат подготовлен. Прежняя версия и её личные настройки вернутся после перезапуска."};Replace(next);return Clone(next);
        }finally{gate.Release();}
    }
    public async Task SetEnabledAsync(string id,bool enabled,Func<string,CancellationToken,Task> stop,CancellationToken ct=default){
        await gate.WaitAsync(ct);try{var old=Find(id);if(!enabled)await stop(id,ct);Replace(old with{Enabled=enabled,Notice=enabled?"Включение подготовлено. Перезапустите приложение.":"Расширение отключено. Его данные сохранены."});}finally{gate.Release();}
    }
    public async Task SetConsentAsync(string id,PackageConsent consent,Func<string,CancellationToken,Task> stop,CancellationToken ct=default){
        await gate.WaitAsync(ct);try{var old=Find(id);var manifest=PackageArchive.VerifyDirectory(VersionDirectory(id,old.Selected.Digest),platform,id);consent.Validate(manifest,old.Selected.Digest);await stop(id,ct);Replace(old with{Selected=old.Selected with{Consent=consent},Notice="Разрешения сохранены. Расширение остановлено до перезапуска."});}finally{gate.Release();}
    }
    public async Task RemoveAsync(string id,Func<string,CancellationToken,Task> stop,CancellationToken ct=default){
        await gate.WaitAsync(ct);try{await stop(id,ct);Save(state with{Packages=state.Packages.Where(p=>p.Id!=id).ToArray()});}finally{gate.Release();}
        // Immutable code/state archives are deliberately retained for recovery.
        // They are not in the active index and will never execute automatically.
    }
    public async Task<PackageActivation[]> PrepareBootAsync(CancellationToken ct=default){
        await gate.WaitAsync(ct);try{
            string boot=Path.Combine(root,"boot.json");
            if(File.Exists(boot)){
                var unfinished=Read<BootEntry[]>(boot,65536);
                bool recovered=false;
                foreach(var pending in unfinished){var entry=state.Packages.SingleOrDefault(p=>p.Id==pending.Id&&p.Selected.Digest==pending.Digest);if(entry==null)continue;Replace(entry.Previous is {} previous?entry with{Selected=previous,Previous=null,RestoreOnBoot=previous.StateSnapshot,Notice="Не завершился запуск новой версии. Подготовлен возврат к предыдущей."}:entry with{Enabled=false,Notice="Предыдущий запуск расширения не завершился. Пакет отключён; остальные разделы доступны."});recovered=true;}
                File.Delete(boot);if(recovered)RecoveryNotice="Восстановлено состояние после незавершённого запуска расширения.";
            }
            var activated=new List<PackageActivation>();
            foreach(var installed in state.Packages.ToArray()){
                try{
                    var entry=installed;string directory=VersionDirectory(entry.Id,entry.Selected.Digest);var manifest=PackageArchive.VerifyDirectory(directory,platform,entry.Id);entry.Selected.Consent.Validate(manifest,entry.Selected.Digest);
                    if(entry.RestoreOnBoot is {} hash){
                        if(privateState==null)throw new PackageException("state-restore","Хост не поддерживает восстановление личных настроек.");string file=TrustedExtensionLoader.Contained(root,"state/"+entry.Id+"/"+hash+".json");PackageArchive.NoLinks(file);
                        using var snapshot=new MemoryStream();await using(var source=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
                            if(source.Length>4*1024*1024)throw new PackageException("state-quota","Копия настроек больше4МиБ; модуль не запущен.");byte[] chunk=new byte[32768];int n;
                            while((n=await source.ReadAsync(chunk,ct))>0){if(snapshot.Length+n>4*1024*1024)throw new PackageException("state-quota","Копия настроек больше4МиБ; модуль не запущен.");snapshot.Write(chunk,0,n);}
                        }
                        var bytes=snapshot.ToArray();if(Convert.ToHexString(SHA256.HashData(bytes))!=hash)throw new PackageException("state-hash","Копия настроек повреждена; модуль не запущен.");
                        await privateState.Restore(entry.Id,bytes,ct);entry=entry with{RestoreOnBoot=null};Replace(entry);
                    }
                    if(entry.Enabled)activated.Add(new(Clone(entry),manifest,directory,Read<Dictionary<string,string>>(Path.Combine(directory,"files.sha256.json"),1024*1024)));
                }catch(Exception e)when(e is not OutOfMemoryException and not OperationCanceledException){Replace(installed with{Enabled=false,Notice=e is PackageException pe?pe.Message:"Пакет повреждён или недоступен. Его файлы и данные сохранены."});}
            }
            // Written before any package constructor/Register/Start can run.
            AtomicJson(boot,activated.Select(a=>new BootEntry(a.Installed.Id,a.Installed.Selected.Digest)).ToArray());
            return activated.ToArray();
        }finally{gate.Release();}
    }
    public async Task CompleteBootAsync(IReadOnlySet<string> failed,CancellationToken ct=default){
        await gate.WaitAsync(ct);try{
            foreach(var id in failed){var old=state.Packages.SingleOrDefault(p=>p.Id==id);if(old==null)continue;Replace(old.Previous is {} previous?old with{Selected=previous,Previous=null,RestoreOnBoot=previous.StateSnapshot,Notice="Запуск новой версии завершился ошибкой. Предыдущая версия подготовлена к следующему запуску."}:old with{Enabled=false,Notice="Расширение не запустилось и отключено. Данные сохранены."});}
            string boot=Path.Combine(root,"boot.json");if(File.Exists(boot))File.Delete(boot);
        }finally{gate.Release();}
    }
    public PackageManifest Manifest(string id){var entry=Find(id);return PackageArchive.VerifyDirectory(VersionDirectory(id,entry.Selected.Digest),platform,id);}
    public static string? DependencyError(PackageManifest manifest,IReadOnlyDictionary<string,string> available){
        foreach(var dependency in manifest.Dependencies){if(!available.TryGetValue(dependency,out var version))return "Нужно установить или включить: "+dependency;
            if(manifest.DependencyVersions.TryGetValue(dependency,out var bound)){var actual=System.Version.Parse(version);if(actual<System.Version.Parse(bound.Minimum)||bound.MaximumExclusive!=null&&actual>=System.Version.Parse(bound.MaximumExclusive))return "Несовместимая версия зависимости "+dependency+": "+version;}}
        return null;
    }
    public void Dispose(){if(disposed)return;disposed=true;lease.Dispose();}
}
