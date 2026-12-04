using MediaHub.Application.Contracts;
using MediaHub.Extensibility;
using MediaHub.Hosting;
using MediaHub.Infrastructure;
using Microsoft.Data.Sqlite;
using System.Diagnostics;
using System.Text.Json;
using System.Security.Cryptography;

if(args.Length==1&&args[0]==ScriptProcess.WorkerArgument){Environment.ExitCode=await ScriptProcess.RunWorkerAsync();return;}
if(args.FirstOrDefault()=="--extension-scenario"){await ExtensionScenarios.Run(args.Skip(1).ToArray());return;}
if(args.FirstOrDefault()=="--release-scenario"){await ReleaseScenarios.Run(args.Skip(1).ToArray());return;}
if(args.FirstOrDefault()=="--release-soak-prepare"){await ReleaseSoak.Prepare(args[1],args[2],args[3]);return;}
if(args.FirstOrDefault()=="--release-torrent-scenario"){await ReleaseSoak.Torrent(args[1],args[2]);return;}
if(args.FirstOrDefault()=="--profile-restore-crash"){ReleaseScenarios.CrashChild(args[1],args[2],args[3]);return;}
if(args.FirstOrDefault()=="--desktop-peer-agent"){await DesktopPeerAgent.Run(Path.GetFullPath(args[1]),args[2],args.Skip(3).Contains("--qualification"));return;}
if(args.FirstOrDefault()=="--video-submit-scenario"){await VideoSubmissionScenario.Run(Path.GetFullPath(args[1]));return;}
if(args.FirstOrDefault()=="--android-design-download-errors"){await AndroidDesignFixScenario.Run(Path.GetFullPath(args[1]));return;}
if(args.FirstOrDefault()=="--stage89-documents"){await DocumentScenarios.Run(Path.GetFullPath(args[1]),args[2]);return;}
if(args.FirstOrDefault()=="--stage89-prepare-reader"){await DocumentScenarios.PrepareReader(Path.GetFullPath(args[1]));return;}
if(args.FirstOrDefault()=="--stage89-doc-crash-child"){await DocumentScenarios.CrashChild(Path.GetFullPath(args[1]));return;}
if(args.FirstOrDefault()=="--stage89-import-crash-child"){await DocumentScenarios.ImportCrashChild(Path.GetFullPath(args[1]));return;}
if(args.FirstOrDefault()=="--stage7-http"){await LinuxHttpScenario.Run(Path.GetFullPath(args[1]),args[2]);return;}
if(args.FirstOrDefault()=="--linux-path-scenario"){await LinuxPathScenario.Run(Path.GetFullPath(args[1]));return;}
if(args.FirstOrDefault()=="--downloads-live"){await DownloadChecks.LiveAsync(Path.GetFullPath(args[1]));return;}
if(args.FirstOrDefault()=="--aniliberty-live"){
    try{await SourceChecks.LiveAsync(Path.GetFullPath(args[1]));}catch(Exception error){Console.Error.WriteLine(error.GetType().Name+": "+error.Message);Environment.ExitCode=1;}
    return;
}
if(args.FirstOrDefault()=="--resolve-magnet"){Environment.ExitCode=await MediaHub.Infrastructure.Downloads.MagnetResolver.RunChildAsync(args.Length>1?settings=>new MonoTorrent.Client.ClientEngine(settings,MonoTorrent.Factories.Default.WithDhtCreator(()=>new MetadataPeers(args[1]))):null);return;}
if(args.FirstOrDefault()=="--download-crash-child"){await DownloadChecks.CrashChildAsync(args[1]);return;}
if(args.FirstOrDefault()=="--stage5-crash-child"){await DownloadChecks.Stage5CrashChildAsync(args[1],args[2]);return;}
if(args.FirstOrDefault()=="--crash-profile"){
    var crashed=new SqliteProfile(args[1]);await crashed.WriteAsync("host","committed","\"данные до crash\"");Environment.Exit(17);
}
var root=Path.GetFullPath(args[0]);var temp=args.Length>1?Path.GetFullPath(args[1]):Path.Combine(Path.GetTempPath(),"mediahub-runtime-tests-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(temp);
var checks=new Dictionary<string,bool>();
void Assert(bool value,string message="Assertion failed"){if(!value)throw new InvalidOperationException(message);}
async Task Check(string name,Func<Task> test){await test();checks.Add(name,true);}
async Task Reject(Func<Task> action){try{await action();}catch(Exception){return;}throw new Exception("Expected rejection");}
string Folder(string id)=>Path.Combine(temp,id);
ExtensionManifest Manifest(string id,params string[] deps)=>new(){Id=id,Name=id,Version="2026.4.9.23",Assembly="unused.dll",EntryType="Unused",Dependencies=deps};
try{
    await Check("sqlite_migration_settings_unicode_int64_and_reopen",async()=>{
        await using(var db=new SqliteProfile(Folder("durable"))){await db.WriteAsync("host","setting","{\"текст\":\"Ёж №1\",\"counter\":\"9223372036854775807\"}");await db.ForExtension("sample.one").WriteAsync("key","\"first\"");await db.ForExtension("sample.two").WriteAsync("key","\"second\"");}
        await using var reopened=new SqliteProfile(Folder("durable"));Assert(!reopened.RecoveredUncleanShutdown);Assert((await reopened.ReadAsync("host","setting"))!.Contains("9223372036854775807"));Assert(await reopened.ForExtension("sample.one").ReadAsync("key")=="\"first\""&&await reopened.ForExtension("sample.two").ReadAsync("key")=="\"second\"");
        using var sql=new SqliteConnection("Data Source="+Path.Combine(Folder("durable"),"profile.db")+";Pooling=False");sql.Open();using var c=sql.CreateCommand();c.CommandText="PRAGMA user_version";Assert(Convert.ToInt32(c.ExecuteScalar())==SqliteProfile.SchemaVersion);
    });
    await Check("single_profile_owner_and_cancelled_write_no_effect",async()=>{
        await using var db=new SqliteProfile(Folder("lease"));await Reject(async()=>{await using var second=new SqliteProfile(Folder("lease"));});
        using var cancelled=new CancellationTokenSource();cancelled.Cancel();await Reject(()=>db.WriteAsync("host","cancelled","true",cancelled.Token));Assert(await db.ReadAsync("host","cancelled")==null);
    });
    await Check("writer_fifo_commits_last_snapshot_under_concurrency",async()=>{
        await using var db=new SqliteProfile(Folder("fifo"));var writes=Enumerable.Range(0,100).Select(i=>db.WriteAsync("host","snapshot",i.ToString())).ToArray();await Task.WhenAll(writes);Assert(await db.ReadAsync("host","snapshot")=="99");
    });
    await Check("settings_reject_duplicate_keys_and_oversized_payload",async()=>{
        await using var db=new SqliteProfile(Folder("validation"));await Reject(()=>db.WriteAsync("host","dup","{\"a\":1,\"a\":2}"));await Reject(()=>db.WriteAsync("host","big",JsonSerializer.Serialize(new string('x',70000))));Assert(await db.ReadAsync("host","dup")==null);
    });
    await Check("online_sqlite_backup_is_consistent_with_open_wal",async()=>{
        await using var db=new SqliteProfile(Folder("backup"));await db.WriteAsync("host","backup","\"до копии\"");var path=await db.BackupAsync();await db.WriteAsync("host","backup","\"после копии\"");
        using var copy=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=path,Mode=SqliteOpenMode.ReadOnly,Pooling=false}.ToString());copy.Open();using var c=copy.CreateCommand();c.CommandText="SELECT json FROM settings WHERE owner='host' AND key='backup'";Assert((string?)c.ExecuteScalar()=="\"до копии\"");c.CommandText="PRAGMA quick_check";Assert((string?)c.ExecuteScalar()=="ok");
    });
    await Check("diagnostics_do_not_persist_exception_message_or_tokens",async()=>{
        await using var db=new SqliteProfile(Folder("diagnostics"));var id=await db.RecordAsync("service.failed",new InvalidOperationException("TOKEN_SECRET C:/private/file"));var text=JsonSerializer.Serialize(await db.DiagnosticsAsync());Assert(text.Contains(id)&&text.Contains("InvalidOperationException")&&!text.Contains("TOKEN_SECRET")&&!text.Contains("private"));
    });
    await Check("future_schema_refused_without_modifying_database",async()=>{
        var directory=Folder("future");await using(var db=new SqliteProfile(directory)){await db.WriteAsync("host","saved","true");}
        var path=Path.Combine(directory,"profile.db");using(var sql=new SqliteConnection("Data Source="+path+";Pooling=False")){sql.Open();using var c=sql.CreateCommand();c.CommandText="PRAGMA user_version=99";c.ExecuteNonQuery();}
        var before=SHA256.HashData(File.ReadAllBytes(path));bool failed=false;try{await using var future=new SqliteProfile(directory);}catch(InvalidDataException){failed=true;}Assert(failed&&before.SequenceEqual(SHA256.HashData(File.ReadAllBytes(path))));
    });
    await Check("failed_upgrade_rolls_back_schema_and_keeps_pre_migration_backup",async()=>{
        var directory=Folder("migration");await using(var first=new SqliteProfile(directory)){await first.WriteAsync("host","value","123");}
        var steps=SqliteProfile.Migrations.Concat(new[]{new SchemaMigration(SqliteProfile.SchemaVersion+1,"CREATE TABLE future_table(id INTEGER); INSERT INTO missing_table VALUES(1);")}).ToArray();
        await Reject(()=>Task.Run(()=>new SqliteProfile(directory,steps)));
        await using(var reopened=new SqliteProfile(directory)){Assert(await reopened.ReadAsync("host","value")=="123");}
        using var sql=new SqliteConnection("Data Source="+Path.Combine(directory,"profile.db")+";Pooling=False");sql.Open();using var command=sql.CreateCommand();command.CommandText="SELECT count(*) FROM sqlite_master WHERE name='future_table'";Assert(Convert.ToInt32(command.ExecuteScalar())==0);command.CommandText="PRAGMA user_version";Assert(Convert.ToInt32(command.ExecuteScalar())==SqliteProfile.SchemaVersion);
        Assert(Directory.GetFiles(Path.Combine(directory,"backups"),"before-migration-v"+SqliteProfile.SchemaVersion+"-*.db").Length==1);
    });
    await Check("corrupt_profile_preserved_for_recovery",async()=>{
        var directory=Folder("corrupt");Directory.CreateDirectory(directory);var path=Path.Combine(directory,"profile.db");File.WriteAllText(path,"original corrupt profile");await Reject(()=>Task.Run(()=>new SqliteProfile(directory)));Assert(File.ReadAllText(path)=="original corrupt profile");
    });
    await Check("crash_recovery_keeps_committed_state_and_unclean_marker",async()=>{
        var start=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true};
        if(Path.GetFileNameWithoutExtension(Environment.ProcessPath!).Equals("dotnet",StringComparison.OrdinalIgnoreCase))start.ArgumentList.Add(typeof(Fixture).Assembly.Location);
        start.ArgumentList.Add("--crash-profile");start.ArgumentList.Add(Folder("crash"));using var child=Process.Start(start)!;await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));Assert(child.ExitCode==17);
        await using var db=new SqliteProfile(Folder("crash"));Assert(db.RecoveredUncleanShutdown&&(await db.ReadAsync("host","committed"))!.Contains("crash"));
    });
    await Check("lifecycle_topological_start_reverse_stop_and_resource_ownership",async()=>{
        var log=new List<string>();using var registry=new ExtensionRegistry();
        registry.Register(Manifest("test.child","test.parent"),new Fixture("test.child",()=>{log.Add("start child");return Task.CompletedTask;},()=>{log.Add("stop child");return Task.CompletedTask;},()=>log.Add("dispose child")));
        registry.Register(Manifest("test.parent"),new Fixture("test.parent",()=>{log.Add("start parent");return Task.CompletedTask;},()=>{log.Add("stop parent");return Task.CompletedTask;},()=>log.Add("dispose parent")));
        Assert(registry.Sections.Count==0);await registry.StartAsync();Assert(registry.Sections.Count==2);await registry.StopAllAsync();
        Assert(log.SequenceEqual(new[]{"start parent","start child","stop child","dispose child","stop parent","dispose parent"}),string.Join(',',log));
    });
    await Check("scope_cancellation_drains_work_before_resource_disposal",async()=>{
        var ended=false;var disposedAfterWork=false;using var registry=new ExtensionRegistry();var extension=new Fixture("test.worker",dispose:()=>disposedAfterWork=ended);registry.Register(Manifest("test.worker"),extension);await registry.StartAsync();
        var ready=new TaskCompletionSource();var running=extension.Scope!.RunAsync(async cancellation=>{ready.SetResult();try{await Task.Delay(Timeout.Infinite,cancellation);}finally{ended=true;}});await ready.Task;
        await registry.SetEnabledAsync("test.worker",false);await Reject(()=>running);Assert(ended&&disposedAfterWork&&!registry.RestartRequired);
    });
    await Check("scope_generation_blocks_stale_callbacks_after_reenable",async()=>{
        await using var db=new SqliteProfile(Folder("scoped"));using var registry=new ExtensionRegistry(db.ForExtension);var extension=new Fixture("test.generation");registry.Register(Manifest("test.generation"),extension);await registry.StartAsync();var old=extension.Scope!;
        await old.State.WriteAsync("value","true");await registry.SetEnabledAsync("test.generation",false);await registry.SetEnabledAsync("test.generation",true);
        Assert(!old.IsCurrent&&extension.Scope!.Generation>old.Generation);await Reject(()=>old.State.WriteAsync("value","false").AsTask());Assert(await extension.Scope!.State.ReadAsync("value")=="true");await registry.StopAllAsync();
    });
    await Check("start_failure_hides_contributions_and_disposes_scope",async()=>{
        bool disposed=false;using var registry=new ExtensionRegistry();registry.Register(Manifest("test.failed"),new Fixture("test.failed",()=>throw new InvalidOperationException("failure"),dispose:()=>disposed=true));await registry.StartAsync();Assert(!registry.IsActive("test.failed")&&registry.Sections.Count==0&&disposed&&registry.Lifecycle.Single().Phase==ExtensionPhase.Faulted);
    });
    await Check("stop_timeout_quarantines_module_without_disposing_or_restarting",async()=>{
        var release=new TaskCompletionSource();bool disposed=false;using var registry=new ExtensionRegistry(deadline:TimeSpan.FromMilliseconds(40));var module=new Fixture("test.hung",stop:()=>release.Task,dispose:()=>disposed=true);registry.Register(Manifest("test.hung"),module);await registry.StartAsync();await registry.SetEnabledAsync("test.hung",false);Assert(registry.RestartRequired&&!registry.IsActive("test.hung")&&!disposed);await registry.SetEnabledAsync("test.hung",true);Assert(registry.RestartRequired&&module.Starts==1&&!disposed);release.SetResult();
    });
    await Check("start_timeout_does_not_publish_or_restart_late_generation",async()=>{
        var release=new TaskCompletionSource();using var registry=new ExtensionRegistry(deadline:TimeSpan.FromMilliseconds(40));var module=new Fixture("test.slow",start:()=>release.Task);registry.Register(Manifest("test.slow"),module);await registry.StartAsync();Assert(registry.RestartRequired&&registry.Sections.Count==0&&module.Scope!.Stopping.IsCancellationRequested);release.SetResult();await Task.Delay(20);Assert(!registry.IsActive("test.slow"));
    });
    await Check("disable_parent_preserves_explicit_child_intent",async()=>{
        using var registry=new ExtensionRegistry();registry.Register(Manifest("test.parent"),new Fixture("test.parent"));registry.Register(Manifest("test.child","test.parent"),new Fixture("test.child"));await registry.StartAsync();await registry.SetEnabledAsync("test.child",false);await registry.SetEnabledAsync("test.parent",false);await registry.SetEnabledAsync("test.parent",true);Assert(registry.IsActive("test.parent")&&!registry.IsActive("test.child")&&!registry.Statuses.Single(s=>s.Id=="test.child").RequestedEnabled);await registry.StopAllAsync();
    });
    await Check("scope_background_failure_is_observed_and_stop_still_drains",async()=>{
        var observed=new TaskCompletionSource<Exception>();using var registry=new ExtensionRegistry();registry.OperationalError+=(id,error)=>observed.TrySetResult(error);
        var module=new Fixture("test.workerror");registry.Register(Manifest("test.workerror"),module);await registry.StartAsync();
        await Reject(()=>module.Scope!.RunAsync(_=>throw new InvalidOperationException("failure")));Assert(await observed.Task.WaitAsync(TimeSpan.FromSeconds(2)) is InvalidOperationException);await registry.StopAllAsync();Assert(!registry.RestartRequired);
    });
    await Check("scope_work_quota_is_bounded_and_shutdown_cancels_all",async()=>{
        using var registry=new ExtensionRegistry();var module=new Fixture("test.quota");registry.Register(Manifest("test.quota"),module);await registry.StartAsync();
        var tasks=Enumerable.Range(0,128).Select(_=>module.Scope!.RunAsync(c=>Task.Delay(Timeout.Infinite,c))).ToArray();
        await Reject(()=>module.Scope!.RunAsync(_=>Task.CompletedTask));await registry.StopAllAsync();Assert(tasks.All(t=>t.IsCompleted)&&!registry.RestartRequired);
    });
    await Check("registration_namespace_and_service_api_compatibility_retained",()=>{Assert(ServiceApi.Major==1&&ServiceApi.Minor==8&&ExtensionApi.Major==1&&ExtensionApi.Minor==11);return Task.CompletedTask;});
    foreach(var (name,check) in SourceChecks.All())await Check(name,check);
    foreach(var (name,check) in DownloadChecks.All(temp).Concat(DownloadChecks.CrashChecks(temp)).Concat(DownloadChecks.QueueChecks(temp)).Concat(DownloadChecks.MediaDirectoryChecks(temp)).Concat(DownloadChecks.MediaImportChecks(temp)).Concat(DownloadChecks.Stage5(temp)).Concat(DownloadChecks.Stage6(temp)))await Check(name,check);
    var report=new{passed=true,version=typeof(SqliteProfile).Assembly.GetName().Version!.ToString(),count=checks.Count,checks};File.WriteAllText(Path.Combine(root,"validation/runtime-tests.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));Console.WriteLine(JsonSerializer.Serialize(new{passed=true,checks=checks.Count}));
}catch(Exception error){Console.Error.WriteLine(error);Environment.ExitCode=1;}
finally{
    var target=Path.GetFullPath(temp);if(Path.GetDirectoryName(target)!=Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar)||!Path.GetFileName(target).StartsWith("mediahub-runtime-tests-",StringComparison.Ordinal))throw new InvalidOperationException("Unsafe test cleanup path");if(args.Length==1){SqliteConnection.ClearAllPools();Directory.Delete(target,true);}
}

sealed class Fixture(string id,Func<Task>? start=null,Func<Task>? stop=null,Action? dispose=null):IExtension,IFeatureLifecycle {
    public IManagedCapabilityScope? Scope;public int Starts;
    public void Register(IExtensionRegistrar registrar)=>registrar.AddSection(new(id+":section",id,"books"));
    public async ValueTask StartAsync(ICapabilityScope scope,CancellationToken cancellation){Scope=(IManagedCapabilityScope)scope;Starts++;if(dispose!=null)Scope.Own(new Owned(dispose));if(start!=null)await start();}
    public async ValueTask StopAsync(CancellationToken cancellation){if(stop!=null)await stop();}
}
sealed class Owned(Action dispose):IAsyncDisposable { public ValueTask DisposeAsync(){dispose();return ValueTask.CompletedTask;} }
