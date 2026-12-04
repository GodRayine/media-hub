using System.Text.Json;
using MediaHub.Hosting;
using MediaHub.Infrastructure;

namespace MediaHub.Desktop;

// Offline developer/administrator entry. Mutations require an explicit profile
// and its exclusive SQLite lease; it cannot edit the profile of a running app.
internal static class ExtensionCommand {
    public static async Task<int> RunAsync(string[] args){
        string? report=null;object result;int exit=0;
        try{
            if(args.Length<2)throw new ArgumentException("Extension command required");string operation=args[1];var options=new Dictionary<string,List<string>>(StringComparer.Ordinal);
            for(int i=2;i<args.Length;i++){
                string key=args[i];if(!new[]{"--profile","--package","--id","--accept-sha256","--grant","--domain","--report","--trust-dotnet"}.Contains(key))throw new ArgumentException("Unknown extension option: "+key);
                string value=key=="--trust-dotnet"?"true":++i<args.Length?args[i]:throw new ArgumentException("Missing option value");if(!options.TryGetValue(key,out var values))options[key]=values=[];values.Add(value);
            }
            string One(string key,bool required=true){if(!options.TryGetValue(key,out var values)){if(required)throw new ArgumentException("Required: "+key);return "";}if(values.Count!=1)throw new ArgumentException("Repeated: "+key);return values[0];}
            report=Path.GetFullPath(One("--report"));string platform=OperatingSystem.IsWindows()?"windows":"linux";
            if(operation=="inspect"){
                var inspected=await Task.Run(()=>PackageArchive.VerifyFile(Path.GetFullPath(One("--package")),platform));result=new{passed=true,operation,digest=inspected.Digest,manifest=inspected.Manifest,files=inspected.Files.Count};
            }else{
                await using var profile=new SqliteProfile(Path.GetFullPath(One("--profile")));
                using var store=new ExtensionPackageStore(profile.DirectoryPath,platform,["media.video","media.documents","media.devices"],new(profile.ExportExtensionStateAsync,profile.RestoreExtensionStateAsync));
                Task Stop(string id,CancellationToken ct)=>Task.CompletedTask;
                switch(operation){
                    case "list":break;
                    case "install":{
                        var preview=await store.PreviewAsync(Path.GetFullPath(One("--package")));
                        var consent=new PackageConsent(One("--accept-sha256").ToUpperInvariant(),One("--trust-dotnet",false)=="true",options.GetValueOrDefault("--grant",[]).ToArray(),options.GetValueOrDefault("--domain",[]).ToArray());
                        await store.InstallAsync(preview.Ticket,consent,Stop);break;
                    }
                    case "rollback":await store.RollbackAsync(One("--id"),Stop);break;
                    case "disable":await store.SetEnabledAsync(One("--id"),false,Stop);break;
                    case "enable":await store.SetEnabledAsync(One("--id"),true,Stop);break;
                    case "remove":await store.RemoveAsync(One("--id"),Stop);break;
                    default:throw new ArgumentException("Use inspect, list, install, rollback, enable, disable or remove");
                }
                result=new{passed=true,operation,packages=store.Installed,restartRequired=operation!="list"};
            }
        }catch(Exception e)when(e is not OutOfMemoryException){exit=2;result=new{passed=false,code=e is PackageException p?p.Code:e.GetType().Name,message=e is PackageException?e.Message:"Команда не выполнена. Проверьте аргументы и полностью закройте приложение перед изменением профиля."};}
        if(report!=null){Directory.CreateDirectory(Path.GetDirectoryName(report)!);await File.WriteAllTextAsync(report,JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true,PropertyNamingPolicy=JsonNamingPolicy.CamelCase}));}
        else Console.Error.WriteLine("Use --report <JSON file> to receive the result.");return exit;
    }
}
