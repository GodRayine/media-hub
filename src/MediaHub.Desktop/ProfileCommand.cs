using System.Text.Json;
using MediaHub.Infrastructure;
namespace MediaHub.Desktop;

static class ProfileCommand {
    public static int Run(string[] args){
        string? report=null;object result;int exit=0;
        try{
            if(args.Length<2)throw new ArgumentException("Use backup, inspect or restore");var options=new Dictionary<string,string>();
            for(int i=2;i<args.Length;i++){string key=args[i];if(key is not ("--profile" or "--file" or "--accept-sha256" or "--report")||!options.TryAdd(key,++i<args.Length?args[i]:throw new ArgumentException("Missing value")))throw new ArgumentException("Invalid or repeated option");}
            string Required(string key)=>options.GetValueOrDefault(key)??throw new ArgumentException("Required: "+key);
            report=Path.GetFullPath(Required("--report"));object operation=args[1] switch{
                "backup"=>ProfileRecovery.Backup(Required("--profile"),Required("--file"),LaunchOptions.Version),
                "inspect"=>ProfileRecovery.Inspect(Required("--file")),
                "restore"=>ProfileRecovery.Restore(Required("--file"),Required("--profile"),Required("--accept-sha256")),
                _=>throw new ArgumentException("Use backup, inspect or restore")};
            result=new{passed=true,operation=args[1],result=operation};
        }catch(Exception e)when(e is not OutOfMemoryException){exit=2;result=new{passed=false,code=e.GetType().Name,message="Профиль не изменён либо прежняя папка сохранена рядом. Полностью закройте Media Hub; проверьте SHA, путь, свободное место и версию копии.",detail=e is InvalidDataException or ArgumentException?e.Message:null};}
        if(report!=null){Directory.CreateDirectory(Path.GetDirectoryName(report)!);File.WriteAllText(report,JsonSerializer.Serialize(result,new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.CamelCase,WriteIndented=true}));}return exit;
    }
}
