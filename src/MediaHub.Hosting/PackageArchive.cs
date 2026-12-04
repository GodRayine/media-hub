using System.IO.Compression;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MediaHub.Hosting;

public sealed record VerifiedPackage(PackageManifest Manifest,string Digest,IReadOnlyDictionary<string,string> Files);

public static class PackageArchive {
    public const long MaxArchive=64L*1024*1024,MaxExpanded=256L*1024*1024;
    const string Inventory="files.sha256.json";
    static readonly HashSet<string> Reserved=new(["CON","PRN","AUX","NUL","CLOCK$",..Enumerable.Range(0,10).Select(n=>"COM"+n),..Enumerable.Range(0,10).Select(n=>"LPT"+n)],StringComparer.OrdinalIgnoreCase);
    public static string SafeName(string name){
        if(string.IsNullOrWhiteSpace(name)||name.Length>240||name.Contains('\\')||name.StartsWith('/')||name.Any(c=>char.IsControl(c)||c is ':' or '*' or '?' or '"' or '<' or '>' or '|')||name!=name.Normalize(NormalizationForm.FormC))throw new PackageException("archive-path","Пакет содержит недопустимый путь.");
        foreach(var segment in name.Split('/'))if(segment.Length is <1 or >100||segment is "." or ".."||segment.EndsWith('.')||segment.EndsWith(' ')||Reserved.Contains(segment.Split('.')[0]))throw new PackageException("archive-path","Пакет содержит небезопасное имя файла.");
        return name;
    }
    internal static void NoLinks(string path){
        for(var item=new DirectoryInfo(Path.GetFullPath(path));item!=null;item=item.Parent)if(item.Exists&&(item.Attributes&FileAttributes.ReparsePoint)!=0)throw new PackageException("store-link","Каталог пакетов не должен проходить через ссылку или reparse point.");
        if(File.Exists(path)&&(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new PackageException("store-link","Файл пакета заменён ссылкой.");
    }
    static byte[] Read(ZipArchiveEntry entry,int maximum){
        if(entry.Length>maximum)throw new PackageException("metadata-size","Превышен размер метаданных или скрипта.");
        using var buffer=new MemoryStream();using var source=entry.Open();byte[] chunk=new byte[32768];int n;while((n=source.Read(chunk))>0){if(buffer.Length+n>maximum||buffer.Length+n>entry.Length)throw new PackageException("archive-size","Некорректная длина файла.");buffer.Write(chunk,0,n);}if(buffer.Length!=entry.Length)throw new PackageException("archive-size","Некорректная длина файла.");return buffer.ToArray();
    }
    internal static void UniqueJson(JsonElement node){
        if(node.ValueKind==JsonValueKind.Object){var names=new HashSet<string>(StringComparer.Ordinal);foreach(var p in node.EnumerateObject()){if(!names.Add(p.Name))throw new PackageException("duplicate-json","Повторное поле JSON: "+p.Name);UniqueJson(p.Value);}}
        else if(node.ValueKind==JsonValueKind.Array)foreach(var n in node.EnumerateArray())UniqueJson(n);
    }
    public static VerifiedPackage Verify(Stream archive,string platform,string? extractTo=null,CancellationToken ct=default){
        if(!archive.CanSeek||archive.Length is <1 or >MaxArchive)throw new PackageException("archive-size","Размер архива должен быть не больше64МиБ.");
        archive.Position=0;string digest=Convert.ToHexString(SHA256.HashData(archive));archive.Position=0;
        using var zip=new ZipArchive(archive,ZipArchiveMode.Read,true);if(zip.Entries.Count is <3 or >4096)throw new PackageException("archive-count","В пакете допускается не более4096 файлов и папок.");
        var entries=new Dictionary<string,ZipArchiveEntry>(StringComparer.Ordinal);var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);long expanded=0;
        foreach(var e in zip.Entries){
            ct.ThrowIfCancellationRequested();bool directory=e.FullName.EndsWith('/');string safe=SafeName(directory?e.FullName[..^1]:e.FullName);
            if(!names.Add(safe)||((e.ExternalAttributes>>16)&0xf000)==0xa000||(e.ExternalAttributes&0x400)!=0)throw new PackageException("archive-link-duplicate","Ссылки, reparse points и повторные пути запрещены.");
            expanded=checked(expanded+e.Length);if(expanded>MaxExpanded||e.Length<0||e.Length>MaxArchive||e.CompressedLength<0||e.CompressedLength>archive.Length||e.CompressedLength==0&&e.Length>0||e.Length>Math.Max(1,e.CompressedLength)*100)throw new PackageException("archive-expansion","Превышен предел распаковки256МиБ или коэффициент100:1.");
            if(directory){if(e.Length!=0)throw new PackageException("archive-directory","У каталога не должно быть содержимого.");continue;}
            entries.Add(safe,e);
        }
        if(!entries.TryGetValue("manifest.json",out var manifestEntry)||!entries.TryGetValue(Inventory,out var inventoryEntry)||!entries.TryGetValue("LICENSE",out var license)||license.Length<32)throw new PackageException("package-files","Нужны manifest.json, files.sha256.json и полный LICENSE.");
        byte[] manifestBytes=Read(manifestEntry,64*1024);using(var document=JsonDocument.Parse(manifestBytes,new JsonDocumentOptions{MaxDepth=32}))UniqueJson(document.RootElement);
        var manifest=JsonSerializer.Deserialize<PackageManifest>(manifestBytes,PackageManifest.Json)??throw new PackageException("manifest","Пустой manifest.json.");manifest.Validate(platform);
        byte[] inventoryBytes=Read(inventoryEntry,1024*1024);using(var document=JsonDocument.Parse(inventoryBytes,new JsonDocumentOptions{MaxDepth=4}))UniqueJson(document.RootElement);
        var inventory=JsonSerializer.Deserialize<Dictionary<string,string>>(inventoryBytes)??throw new PackageException("inventory","Пустой перечень SHA-256.");
        if(inventory.Count!=entries.Count-1||!inventory.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(entries.Keys.Where(k=>k!=Inventory)))throw new PackageException("inventory-set","Перечень SHA-256 должен точно покрывать все файлы, кроме самого files.sha256.json.");
        string entry=manifest.Kind=="trusted-feature"?manifest.Assembly:manifest.Entry;
        if(!entries.ContainsKey(entry))throw new PackageException("entry-missing","Entry point отсутствует в пакете.");
        if(manifest.Kind!="trusted-feature"){
            if(entries.Keys.Any(n=>new[]{".dll",".exe",".so",".dylib",".ps1",".bat",".cmd"}.Contains(Path.GetExtension(n).ToLowerInvariant())))throw new PackageException("script-native","Скриптовый пакет не может включать исполняемые или native файлы.");
            _=new UTF8Encoding(false,true).GetString(Read(entries[entry],256*1024));
        }else{
            if(entries.Keys.Any(n=>new[]{"MediaHub.Extensibility.dll","MediaHub.Application.Contracts.dll","MediaHub.Hosting.dll","MediaHub.Infrastructure.dll","MediaHub.Desktop.dll","MediaHub.Desktop.exe"}.Contains(Path.GetFileName(n),StringComparer.OrdinalIgnoreCase)))throw new PackageException("host-contract-copy","Не включайте DLL хоста и общих контрактов в пакет.");
            using var dll=new MemoryStream(Read(entries[entry],(int)MaxArchive));using var pe=new PEReader(dll);if(!pe.HasMetadata)throw new PackageException("managed-entry","Entry .dll должна быть управляемой .NET сборкой.");
        }
        foreach(var asset in manifest.Assets.Values)if(!entries.TryGetValue(asset,out var image)||image.Length>2*1024*1024)throw new PackageException("asset-missing","Изображение отсутствует или больше2МиБ.");
        if(extractTo!=null){NoLinks(extractTo);if(Directory.Exists(extractTo)&&Directory.EnumerateFileSystemEntries(extractTo).Any())throw new PackageException("stage-not-empty","Для распаковки нужен пустой отдельный staging каталог.");Directory.CreateDirectory(extractTo);}
        foreach(var (name,e) in entries){
            ct.ThrowIfCancellationRequested();if(name==Inventory)continue;
            if(!inventory.TryGetValue(name,out var expected)||expected is not {Length:64}||!expected.All(char.IsAsciiHexDigit))throw new PackageException("inventory-hash","Неверный SHA-256 в перечне файлов.");
            string? target=extractTo==null?null:TrustedExtensionLoader.Contained(extractTo,name);FileStream? output=null;
            try{
                if(target!=null){Directory.CreateDirectory(Path.GetDirectoryName(target)!);NoLinks(target);output=new(target,FileMode.CreateNew,FileAccess.Write,FileShare.None);}
                using var input=e.Open();using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);byte[] chunk=new byte[65536];long length=0;int n;
                while((n=input.Read(chunk))>0){ct.ThrowIfCancellationRequested();length+=n;if(length>e.Length)throw new PackageException("archive-size","Файл длиннее заявленного размера.");hash.AppendData(chunk,0,n);output?.Write(chunk,0,n);}
                if(length!=e.Length||!Convert.ToHexString(hash.GetHashAndReset()).Equals(expected,StringComparison.OrdinalIgnoreCase))throw new PackageException("file-hash","Содержимое файла не совпало с SHA-256: "+name);
                output?.Flush(true);
            }finally{output?.Dispose();}
        }
        if(extractTo!=null){var target=Path.Combine(extractTo,Inventory);using var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None);output.Write(inventoryBytes);output.Flush(true);}
        return new(manifest,digest,inventory.ToDictionary(x=>x.Key,x=>x.Value.ToUpperInvariant(),StringComparer.Ordinal));
    }
    public static VerifiedPackage VerifyFile(string path,string platform,string? extractTo=null,CancellationToken ct=default){
        NoLinks(Path.GetFullPath(path));using var source=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);var verified=Verify(source,platform,extractTo,ct);
        if(!Path.GetExtension(path).Equals(verified.Manifest.Kind=="source"?".mhsource":".mhfeature",StringComparison.OrdinalIgnoreCase))throw new PackageException("package-extension","Источник должен иметь расширение .mhsource, функциональный модуль — .mhfeature.");return verified;
    }
    public static PackageManifest VerifyDirectory(string directory,string platform,string expectedId){
        NoLinks(directory);var manifestFile=TrustedExtensionLoader.Contained(directory,"manifest.json");var inventoryFile=TrustedExtensionLoader.Contained(directory,Inventory);
        if(new System.IO.FileInfo(manifestFile).Length>65536||new System.IO.FileInfo(inventoryFile).Length>1024*1024)throw new PackageException("metadata-size","Метаданные установленного пакета превышают предел.");
        var manifest=JsonSerializer.Deserialize<PackageManifest>(File.ReadAllText(manifestFile),PackageManifest.Json)??throw new PackageException("manifest","Не удалось прочитать manifest.");manifest.Validate(platform);if(manifest.Id!=expectedId)throw new PackageException("installed-id","ID установленного пакета изменён.");
        var hashes=JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(inventoryFile))??throw new PackageException("inventory","Повреждён перечень файлов.");
        var files=new List<string>();long expanded=0;
        void Walk(string folder){NoLinks(folder);foreach(var f in Directory.EnumerateFileSystemEntries(folder)){NoLinks(f);if(Directory.Exists(f))Walk(f);else{expanded+=new System.IO.FileInfo(f).Length;if(expanded>MaxExpanded||files.Count>=4096)throw new PackageException("store-quota","Установленный пакет превышает предел.");files.Add(Path.GetRelativePath(directory,f).Replace('\\','/'));}}}
        Walk(directory);if(!hashes.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(files.Where(f=>f!=Inventory)))throw new PackageException("installed-files","Список установленных файлов изменён.");
        foreach(var (name,expected) in hashes){SafeName(name);var path=TrustedExtensionLoader.Contained(directory,name);using var input=File.OpenRead(path);if(!Convert.ToHexString(SHA256.HashData(input)).Equals(expected,StringComparison.OrdinalIgnoreCase))throw new PackageException("installed-hash","Изменён установленный файл: "+name);}
        return manifest;
    }
}
