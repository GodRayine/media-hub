using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;
using MediaHub.Extensibility;

namespace MediaHub.Hosting;

public sealed record CatalogEntry(string Directory, string ManifestSha256, string AssemblySha256);
public sealed class TrustedExtensionLoader : IDisposable {
    readonly List<AssemblyLoadContext> contexts=[];
    public void LoadPackage(PackageActivation package,ExtensionRegistry registry,string platform){
        var manifest=PackageArchive.VerifyDirectory(package.Directory,platform,package.Installed.Id);
        package.Installed.Selected.Consent.Validate(manifest,package.Installed.Selected.Digest);
        if(manifest.Kind!="trusted-feature"){
            registry.Register(manifest.Extension(),manifest.Kind=="source"?new SourceExtension(package):new PortableExtension(package));return;
        }
        string path=Contained(package.Directory,manifest.Assembly);var context=new PluginContext(path);IExtension? instance=null;
        try{
            var assembly=context.LoadFromAssemblyPath(path);var type=assembly.GetType(manifest.EntryType,true)!;
            instance=Activator.CreateInstance(type) as IExtension??throw new InvalidDataException("Entry type must implement the host IExtension");
            registry.Register(manifest.Extension(),instance);contexts.Add(context);
        }catch{if(instance is IDisposable d)d.Dispose();context.Unload();throw;}
    }
    static readonly JsonSerializerOptions JsonOptions=new() { PropertyNameCaseInsensitive=true };
    // Catalog is the explicit local trust boundary, NOT a digital signature or sandbox.
    public void LoadCatalog(string root, ExtensionRegistry registry, string platform) {
        root=Path.GetFullPath(root);
        var catalogFile=Path.Combine(root,"catalog.json");
        if(!File.Exists(catalogFile))return;
        CatalogEntry[] catalog;
        try { catalog=ReadJson<CatalogEntry[]>(catalogFile); }
        catch(Exception e)when(e is IOException or JsonException or InvalidDataException){registry.RecordFailure("catalog",e.Message);return;}
        foreach(var entry in catalog) {
            var id=entry?.Directory??"invalid-catalog-entry";
            try {
                if(entry==null||string.IsNullOrWhiteSpace(entry.Directory)||!IsHash(entry.ManifestSha256)||!IsHash(entry.AssemblySha256))throw new InvalidDataException("Malformed catalog entry");
                var package=Contained(root,entry.Directory);
                var manifestPath=Contained(package,"manifest.json");Verify(manifestPath,entry.ManifestSha256);
                var manifest=ReadJson<ExtensionManifest>(manifestPath);
                ExtensionRegistry.ValidateManifest(manifest);
                id=manifest.Id;
                if(!manifest.Platforms.Contains(platform,StringComparer.Ordinal))throw new InvalidDataException("Unsupported platform");
                var assemblyPath=Contained(package,manifest.Assembly);Verify(assemblyPath,entry.AssemblySha256);
                var context=new PluginContext(assemblyPath);
                try {
                    var assembly=context.LoadFromAssemblyPath(assemblyPath);
                    var type=assembly.GetType(manifest.EntryType,true)!;
                    if(Activator.CreateInstance(type) is not IExtension extension)throw new InvalidDataException("Entry type does not implement host IExtension");
                    try { registry.Register(manifest,extension); }
                    catch { if(extension is IDisposable d)d.Dispose();throw; }
                    contexts.Add(context);
                } catch { context.Unload();throw; }
            }catch(Exception e)when(e is not OutOfMemoryException){registry.RecordFailure(id,e.GetBaseException().Message);}
        }
    }
    static bool IsHash(string? value)=>value!=null&&System.Text.RegularExpressions.Regex.IsMatch(value,"^[0-9A-Fa-f]{64}$");
    public static string Contained(string root,string relative) {
        root=Path.GetFullPath(root);
        if(Path.IsPathRooted(relative))throw new InvalidDataException("Absolute package path is forbidden");
        var path=Path.GetFullPath(Path.Combine(root,relative));
        var prefix=root.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        if(!path.StartsWith(prefix,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal))throw new InvalidDataException("Package path escapes its root");
        for(var current=new FileInfo(path) as FileSystemInfo;current!=null&&current.FullName.Length>root.Length;current=current switch { FileInfo f=>f.Directory, DirectoryInfo d=>d.Parent,_=>null })
            if(current.Exists&&current.LinkTarget!=null)throw new InvalidDataException("Linked package paths are forbidden");
        return path;
    }
    static T ReadJson<T>(string path) {
        if(new FileInfo(path).Length>256*1024)throw new InvalidDataException("Metadata too large");
        return JsonSerializer.Deserialize<T>(File.ReadAllText(path),JsonOptions)??throw new InvalidDataException("Empty metadata");
    }
    static void Verify(string path,string expected) {
        using var stream=File.OpenRead(path);
        var actual=Convert.ToHexString(SHA256.HashData(stream));
        if(!actual.Equals(expected,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Package SHA256 mismatch");
    }
    public void Dispose(){foreach(var c in contexts)c.Unload();contexts.Clear();}
    sealed class PluginContext(string path) : AssemblyLoadContext(isCollectible:true) {
        readonly AssemblyDependencyResolver resolver=new(path);
        protected override Assembly? Load(AssemblyName name) {
            if(name.Name==typeof(IExtension).Assembly.GetName().Name)return typeof(IExtension).Assembly;
            if(name.Name==typeof(MediaHub.Application.Contracts.IFeatureLifecycle).Assembly.GetName().Name)return typeof(MediaHub.Application.Contracts.IFeatureLifecycle).Assembly;
            var resolved=resolver.ResolveAssemblyToPath(name);
            return resolved==null?null:LoadFromAssemblyPath(resolved);
        }
        protected override IntPtr LoadUnmanagedDll(string name) {
            var resolved=resolver.ResolveUnmanagedDllToPath(name);
            return resolved==null?IntPtr.Zero:LoadUnmanagedDllFromPath(resolved);
        }
    }
}
