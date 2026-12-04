using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using MediaHub.Application.Contracts;
using MediaHub.Extensibility;

namespace MediaHub.Hosting;

public sealed record PackageApi(int Major=1,int MinMinor=0);
public sealed record PackagePermission(string Right,string Scope) {
    [JsonIgnore] public string Key=>Right+":"+Scope;
    public Grant ToGrant()=>new(Enum.Parse<MediaHub.Application.Contracts.Right>(Right),Scope);
}
public sealed record PackagePermissions {
    public PackagePermission[] Host {get;init;}=[];
    public string[] NetworkDomains {get;init;}=[];
    public string Storage {get;init;}="module-private";
}
public sealed record DependencyVersion(string Minimum,string? MaximumExclusive=null);
public sealed record PackageManifest {
    public int FormatVersion {get;init;}=1;
    public required string Id {get;init;}
    public required string Name {get;init;}
    public required string Version {get;init;}
    public string Description {get;init;}="";
    public string Publisher {get;init;}="";
    public string Kind {get;init;}="trusted-feature";
    public string Trust {get;init;}="trusted-dotnet";
    public int ApiMajor {get;init;}=1;
    public int MinApiMinor {get;init;}
    public PackageApi? Api {get;init;}
    public int ServiceApiMajor {get;init;}=1;
    public int MinServiceApiMinor {get;init;}
    public string Assembly {get;init;}="";
    public string EntryType {get;init;}="";
    public string Entry {get;init;}="main.js";
    public string[] Dependencies {get;init;}=[];
    public Dictionary<string,DependencyVersion> DependencyVersions {get;init;}=[];
    public string[] Platforms {get;init;}=["windows","linux"];
    public string License {get;init;}="GPL-3.0-only";
    public PackagePermissions Permissions {get;init;}=new();
    public Dictionary<string,string> Assets {get;init;}=[];
    public string Icon {get;init;}="books";
    public string? Section {get;init;}
    public string[] Capabilities {get;init;}=[];
    public ExtensionManifest Extension()=>new(){Id=Id,Name=Name,Version=Version,ApiMajor=Kind=="trusted-feature"?ApiMajor:ExtensionApi.Major,MinApiMinor=Kind=="trusted-feature"?MinApiMinor:15,Assembly=Kind=="trusted-feature"?Assembly:Entry,EntryType=Kind=="trusted-feature"?EntryType:"MediaHub.Hosting.ScriptExtension",Dependencies=Dependencies,Platforms=Platforms,License=License,Trust="trusted-dotnet"};
    internal static readonly JsonSerializerOptions Json=new(){PropertyNamingPolicy=JsonNamingPolicy.CamelCase,WriteIndented=true,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,MaxDepth=32};
    internal static bool IdValid(string? id)=>id is {Length:<=100}&&Regex.IsMatch(id,@"^[a-z][a-z0-9]*(?:[.-][a-z0-9]+)+$");
    static void Label(string value,int maximum,bool empty=false){if(value==null||value.Length>maximum||!empty&&string.IsNullOrWhiteSpace(value)||value.Any(char.IsControl))throw new PackageException("manifest-text","Проверьте название, описание и автора в manifest.json.");}
    public void Validate(string platform){
        if(FormatVersion!=1||!IdValid(Id))throw new PackageException("manifest-id","Нужен formatVersion1 и уникальный ID вида org.author.module.");
        Label(Name,120);Label(Description,2048,true);Label(Publisher,120,true);Label(Icon,64);
        if(!System.Version.TryParse(Version,out var version)||version.Revision<0&&version.Build<0&&version.Minor<0)throw new PackageException("manifest-version","Версия должна состоять из чисел, разделённых точками.");
        if(Kind is not ("trusted-feature" or "source" or "portable-feature"))throw new PackageException("manifest-kind","Неизвестный тип расширения.");
        if(Platforms==null||Platforms.Length is <1 or >3||Platforms.Distinct().Count()!=Platforms.Length||Platforms.Any(s=>s is not ("windows" or "linux" or "android"))||!Platforms.Contains(platform))throw new PackageException("unsupported-platform","Этот пакет не поддерживает текущую платформу: "+platform+".");
        if(ServiceApiMajor!=ServiceApi.Major||MinServiceApiMinor<0||MinServiceApiMinor>ServiceApi.Minor)throw new PackageException("service-api","Пакету нужна другая версия сервисов Media Hub.");
        if(Kind=="trusted-feature"){
            if(Trust!="trusted-dotnet"||ApiMajor!=ExtensionApi.Major||MinApiMinor<0||MinApiMinor>ExtensionApi.Minor||Api!=null)throw new PackageException("ui-api","Несовместимый UI API или модель доверия .NET пакета.");
            PackageArchive.SafeName(Assembly);if(!Assembly.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)||Assembly.Contains('/')||!Regex.IsMatch(EntryType,@"^[A-Za-z_][A-Za-z0-9_.+`]*$"))throw new PackageException("entry","Проверьте имя сборки и public entryType.");
        }else{
            if(Trust!="script"||Api==null||Api.Major!=1||Api.MinMinor<0||Api.MinMinor>(Kind=="source"?0:1)||Assembly.Length!=0||EntryType.Length!=0)throw new PackageException("script-api","Нужен script API1 и модель trust: script, без DLL entry point.");
            PackageArchive.SafeName(Entry);if(!Entry.EndsWith(".js",StringComparison.Ordinal))throw new PackageException("entry","Скриптовому пакету нужен main.js либо другой явно указанный JS entry.");
        }
        if(!new[]{"GPL-3.0-only","GPL-3.0-or-later","MIT","Apache-2.0","BSD-2-Clause","BSD-3-Clause","MPL-2.0","0BSD","CC0-1.0"}.Contains(License))throw new PackageException("license","Укажите поддерживаемый SPDX license и приложите файл LICENSE.");
        if(Dependencies==null||Dependencies.Length>32||Dependencies.Distinct().Count()!=Dependencies.Length||Dependencies.Any(d=>!IdValid(d)||d==Id)||DependencyVersions==null||DependencyVersions.Keys.Any(d=>!Dependencies.Contains(d)))throw new PackageException("dependencies","Проверьте уникальные IDs зависимостей.");
        foreach(var bound in DependencyVersions.Values)if(bound==null||!System.Version.TryParse(bound.Minimum,out var min)||bound.MaximumExclusive!=null&&(!System.Version.TryParse(bound.MaximumExclusive,out var max)||min>=max))throw new PackageException("dependency-version","Неверные границы версии зависимости.");
        if(Section!=null&&(!Section.Contains(':')||!Regex.IsMatch(Section,@"^[a-z][a-z0-9.-]+:[a-z0-9.-]+$")||Section.Split(':')[0]!=Id&&!Dependencies.Contains(Section.Split(':')[0])))throw new PackageException("section","Чужой раздел требует dependency на его расширение.");
        if(Permissions==null||Permissions.Host==null||Permissions.NetworkDomains==null||Permissions.Host.Length>32||Permissions.NetworkDomains.Length>16||Permissions.Storage!="module-private")throw new PackageException("permissions","Неверный список разрешений.");
        var rights=new HashSet<string>(StringComparer.Ordinal);
        foreach(var right in Permissions.Host){if(right==null||!Enum.TryParse<Right>(right.Right,false,out var parsed)||!Enum.IsDefined(parsed)||right.Scope==null||!Regex.IsMatch(right.Scope,@"^[a-z][a-z0-9.-]{0,127}$")||!rights.Add(right.Key))throw new PackageException("permission","Неверное или повторное разрешение хоста.");}
        if(Permissions.NetworkDomains.Distinct(StringComparer.Ordinal).Count()!=Permissions.NetworkDomains.Length||Permissions.NetworkDomains.Any(d=>!Domain(d)))throw new PackageException("domain","Укажите точные HTTPS домены ASCII/IDNA в нижнем регистре, без wildcard, IP и портов.");
        if(Kind!="source"&&Permissions.NetworkDomains.Length>0)throw new PackageException("domain-kind","Сетевой брокер предназначен для source пакетов.");
        if(Kind=="source"&&(!Dependencies.Contains("media.video")||Section!="media.video:section"||!rights.Contains("SourceHttp:"+Id)))throw new PackageException("source-integration","Источник должен объявить dependency media.video, section media.video:section и SourceHttp со своим ID.");
        if(Assets==null||Assets.Count>64)throw new PackageException("assets","Слишком много ресурсов.");
        foreach(var asset in Assets){if(!Regex.IsMatch(asset.Key,@"^[A-Za-z0-9_-]{1,64}$"))throw new PackageException("asset-key","Неверный ключ ресурса.");PackageArchive.SafeName(asset.Value);if(!new[]{".png",".jpg",".jpeg"}.Contains(Path.GetExtension(asset.Value).ToLowerInvariant()))throw new PackageException("asset-format","Ресурсы изображений: PNG или JPEG.");}
        if(Capabilities==null||Capabilities.Length>16||Capabilities.Any(c=>c is not ("search" or "release" or "download-options")))throw new PackageException("capabilities","Неизвестная возможность источника.");
    }
    static bool Domain(string? value)=>value is {Length:>0 and <=253}&&value==value.ToLowerInvariant()&&!System.Net.IPAddress.TryParse(value,out _)&&value.Split('.').Length>=2&&value.Split('.').All(part=>Regex.IsMatch(part,@"^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?$"));
}
public sealed class PackageException(string code,string message):Exception(message){public string Code {get;}=code;}
public sealed record PackageConsent(string Digest,bool TrustedDotnet,string[] Host,string[] NetworkDomains){
    public static PackageConsent None(string digest)=>new(digest,false,[],[]);
    internal void Validate(PackageManifest manifest,string digest){
        if(Digest!=digest||manifest.Kind=="trusted-feature"&&!TrustedDotnet||Host==null||NetworkDomains==null||Host.Distinct().Count()!=Host.Length||NetworkDomains.Distinct().Count()!=NetworkDomains.Length||Host.Except(manifest.Permissions.Host.Select(p=>p.Key)).Any()||NetworkDomains.Except(manifest.Permissions.NetworkDomains).Any())throw new PackageException("consent","Подтвердите доверие точному пакету и выберите только заявленные им разрешения.");
    }
}
