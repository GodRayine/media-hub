using MediaHub.Hosting;
using MediaHub.Infrastructure;
using System.Runtime.InteropServices;
using System.Text.Json;
namespace MediaHub.Desktop;

static class LaunchOptions {
    public static string Version=>typeof(LaunchOptions).Assembly.GetName().Version!.ToString();
    public static string DefaultProfile=>Path.Combine(OperatingSystem.IsWindows()?Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData):Environment.GetEnvironmentVariable("XDG_DATA_HOME")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".local/share"),"MediaHub");
    public static ShellOptions Current { get; private set; }=new(Path.Combine(AppContext.BaseDirectory,"extensions"),DefaultProfile);
    public static bool Smoke { get; private set; }
    public static bool ExitAfterStartup { get; private set; }
    public static string? ReportPath { get; private set; }
    public static void Parse(string[] args){
        string? mediaRoot=null;string profile=Environment.GetEnvironmentVariable("MEDIAHUB_PROFILE")??DefaultProfile,catalog=Path.Combine(AppContext.BaseDirectory,"extensions");bool tray=true;
        for(int i=0;i<args.Length;i++)switch(args[i]){
            case "--profile" when i+1<args.Length:profile=Path.GetFullPath(args[++i]);break;
            case "--media-root" when i+1<args.Length:mediaRoot=Path.GetFullPath(args[++i]);break;
            case "--catalog" when i+1<args.Length:catalog=Path.GetFullPath(args[++i]);break;
            case "--report" when i+1<args.Length:ReportPath=Path.GetFullPath(args[++i]);break;
            case "--smoke-profile":Smoke=true;break;
            case "--exit-after-startup":ExitAfterStartup=true;break;
            case "--no-tray":tray=false;break;
            default:throw new ArgumentException("Unknown or incomplete option: "+args[i]);
        }
        Current=new(catalog,Path.GetFullPath(profile),true,true,tray){MediaRoot=mediaRoot};
    }
    public static async Task<int> SmokeAsync(){
        await using var profile=new SqliteProfile(Current.ProfileRoot);
        using var registry=new ExtensionRegistry(profile.ForExtension);using var loader=new TrustedExtensionLoader();loader.LoadCatalog(Current.CatalogRoot,registry,OperatingSystem.IsWindows()?"windows":"linux");
        await registry.StartAsync();var statuses=registry.Statuses;var count=registry.Pages.Count;await profile.WriteAsync("host","startup-check","true");await profile.BackupAsync();await registry.StopAllAsync();
        var passed=statuses.Count>0&&statuses.All(s=>s.Active)&&registry.Failures.Count==0&&!registry.RestartRequired;
        var shell=await profile.ReadAsync("host","shell");
        if(ReportPath!=null){Directory.CreateDirectory(Path.GetDirectoryName(ReportPath)!);await File.WriteAllTextAsync(ReportPath,JsonSerializer.Serialize(new{passed,version=Version,packages=statuses,pages=count,schema=SqliteProfile.SchemaVersion,runtime=RuntimeInformation.FrameworkDescription,runtimeDirectory=RuntimeEnvironment.GetRuntimeDirectory(),profile=Current.ProfileRoot,recoveredUnclean=profile.RecoveredUncleanShutdown,shell,lifecycle=registry.Lifecycle},new JsonSerializerOptions{WriteIndented=true}));}
        return passed?0:2;
    }
}
