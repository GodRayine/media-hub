using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using MediaHub.Application.Contracts;
using MediaHub.Hosting;
using MediaHub.Infrastructure;
using Microsoft.Data.Sqlite;

internal static class ReleaseScenarios {
    static string Build=>typeof(ReleaseScenarios).Assembly.GetName().Version!.ToString();
    static readonly List<object> facts=[];
    static void Check(bool value,string label){if(!value)throw new InvalidDataException(label);facts.Add(new{check=label,passed=true});}
    static T Ok<T>(Result<T> result)=>result.Success?result.Value!:throw new InvalidDataException(result.Error!.Code+": "+result.Error.Message);
    static string Hash(string path){using var file=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(file));}
    public static async Task Run(string[] args){
        string mode=args[0],root=Path.GetFullPath(args[1]),report=Path.GetFullPath(args[2]);Directory.CreateDirectory(root);
        try{
            switch(mode){
                case "roundtrip":await Roundtrip(root,args[3],args[4]);break;
                case "crash":await Crash(root);break;
                case "migration":await Migration(root);break;
                case "future":await Future(root);break;
                case "corrupt":case "digest":case "traversal":await Rejected(root,mode);break;
                default:throw new ArgumentException("Unknown selected release scenario");
            }
            await File.WriteAllTextAsync(report,JsonSerializer.Serialize(new{passed=true,build=Build,mode,facts},new JsonSerializerOptions{WriteIndented=true}));
        }catch(Exception e){await File.WriteAllTextAsync(report,JsonSerializer.Serialize(new{passed=false,build=Build,mode,error=e.ToString(),facts},new JsonSerializerOptions{WriteIndented=true}));throw;}
    }
    public static void CrashChild(string profile,string archive,string digest){ProfileRecovery.RestoreCheckpoint=point=>{if(point=="old-moved")Environment.Exit(73);};ProfileRecovery.Restore(archive,profile,digest);throw new InvalidOperationException("Crash checkpoint not reached");}
    static async Task Roundtrip(string root,string package,string movie){
        string directory=Path.Combine(root,"profile"),media=Path.Combine(root,"Media"),documents=Path.Combine(root,"Documents"),archive=Path.Combine(root,"profile.mhbackup");Directory.CreateDirectory(media);string video=Path.Combine(media,"Recovery.mp4");File.Copy(movie,video);string videoHash=Hash(video),identityPin;Guid document,revision;string pdfHash;Guid job=Guid.NewGuid();
        await using(var profile=new SqliteProfile(directory)){
            using var identity=await DesktopPeerIdentity.OpenAsync(directory);identityPin=identity.SpkiSha256;
            await profile.WriteAsync("org.example.feature","note","\"Сохранённая заметка до резервирования\"");
            using(var store=new ExtensionPackageStore(directory,OperatingSystem.IsWindows()?"windows":"linux",["media.video","media.documents","media.devices"],new(profile.ExportExtensionStateAsync,profile.RestoreExtensionStateAsync))){var preview=await store.PreviewAsync(package);await store.InstallAsync(preview.Ticket,new(preview.Digest,true,[],[]),(_,_)=>Task.CompletedTask);}
            var cover=Path.Combine(directory,"covers");Directory.CreateDirectory(cover);await File.WriteAllBytesAsync(Path.Combine(cover,"owned.png"),Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII="));
            await using(var docs=new DocumentLibrary(profile,documents)){
                byte[] pdf=new PdfDocumentBuilder().AddPage(612,792,new PdfContentStreamBuilder().BeginText().SetFont(PdfStandardFont.Helvetica,16).MoveText(72,700).ShowLatin1Text("Recovery: retained original PDF and reading position").EndText()).Build();using var input=new MemoryStream(pdf);var candidate=Ok(await docs.StageImportAsync("Recovery.pdf",input,default));var item=Ok(await docs.ImportAsync(candidate.Id,candidate.Digest,default));document=item.Id;revision=item.Preferred;pdfHash=Convert.ToHexString(SHA256.HashData(pdf));Ok(await docs.PositionAsync(document,new(revision,0,"",12),default));
            }
            Guid downloadRoot=Guid.NewGuid();await profile.WriteDownloadsAsync(JsonSerializer.Serialize(new{Roots=new Dictionary<Guid,string>{{downloadRoot,media}},Jobs=new[]{new{Id=job,Title="Recovery pending download",Address="https://download.blender.org/peach/trailer/trailer_400p.ogg",Torrent=(string?)null,Validator=(string?)null,Total=1234L,Selected=new[]{"0"},Files=new[]{new{Id="0",Name="pending.ogg",Bytes=1234L}},Root=downloadRoot,Status=0,Received=0L,Revision=1L,Error=(object?)null,Sha256=(string?)null}},Receipts=new Dictionary<string,string>(),PeerReceipts=new Dictionary<string,string>()}));
            using var remote=ECDsa.Create(ECCurve.NamedCurves.nistP256);string pin=Convert.ToHexString(SHA256.HashData(remote.ExportSubjectPublicKeyInfo()));Guid peer=Guid.NewGuid();await using(var trust=new PeerTrustStore(profile,identity))await trust.Update(peer,_=>new(peer,pin,"QA peer","https://192.168.1.2:24441",Guid.NewGuid(),"trusted",PeerGrants.None,PeerGrants.None,true,true,DateTimeOffset.UtcNow.AddDays(1),"",1),default);
            // Both the normal backup and restore must refuse a currently open profile.
            bool busy=false;try{ProfileRecovery.Backup(directory,archive,Build);}catch(IOException){busy=true;}Check(busy&&!File.Exists(archive),"Open profile blocks offline backup without partial archive");
        }
        string coverHash=Hash(Path.Combine(directory,"covers/owned.png"));var backup=ProfileRecovery.Backup(directory,archive,Build);Check(!backup.Manifest.Files.ContainsKey("peer-identity.json")&&backup.Manifest.Files.ContainsKey("covers/owned.png"),"Archive includes profile assets and excludes protected identity reference");
        await using(var changed=new SqliteProfile(directory)){await changed.WriteAsync("org.example.feature","note","\"После резервирования\"");}
        await File.WriteAllTextAsync(Path.Combine(directory,"keep-new-user-file.txt"),"Preserve the complete previous profile");
        var restored=ProfileRecovery.Restore(archive,directory,backup.Sha256);Check(restored.PreviousProfile!=null&&File.Exists(Path.Combine(restored.PreviousProfile,"keep-new-user-file.txt")),"Entire previous profile retained after atomic restore");
        await using(var reopened=new SqliteProfile(directory)){
            Check(await reopened.ReadAsync("org.example.feature","note")=="\"Сохранённая заметка до резервирования\"","Private UTF-8 module state restored");Check(Hash(Path.Combine(directory,"covers/owned.png"))==coverHash,"Profile cover restored byte-for-byte");using var identity=await DesktopPeerIdentity.OpenAsync(directory);Check(identity.SpkiSha256==identityPin,"Existing target protected identity retained without exporting its key");
            await using(var trust=new PeerTrustStore(reopened,identity))Check((await trust.ListAsync()).Length==0,"Previous peer trust not resurrected by restore");
            var queue=JsonDocument.Parse((await reopened.ReadDownloadsAsync())!);Check(queue.RootElement.GetProperty("Jobs")[0].GetProperty("Status").GetInt32()==(int)JobState.Paused,"Unfinished download restored paused without automatic network action");
            using(var store=new ExtensionPackageStore(directory,OperatingSystem.IsWindows()?"windows":"linux",["media.video","media.documents","media.devices"])){Check(store.Installed.Length==1&&!store.Installed[0].Enabled&&(await store.PrepareBootAsync()).Length==0,"Restored package cannot execute until explicitly re-enabled");await store.CompleteBootAsync(new HashSet<string>());}
            await using var docs=new DocumentLibrary(reopened,documents);var item=Ok(await docs.GetAsync(document,default));Check(item.Preferred==revision&&item.Position?.Offset==12,"Document UUID/revision/position retained");var page=Ok(await docs.ReadAsync(document,revision,0,600,null,default));Check(page.Raster is {Width:>0}&&page.Words.Any(w=>w.Text.Contains("Recovery")),"Original PDF actually reopens and rasterizes after restore");using var exported=new MemoryStream();Ok(await docs.ExportAsync(document,revision,exported,default));Check(Convert.ToHexString(SHA256.HashData(exported.ToArray()))==pdfHash,"External document bytes unchanged");
        }
        Check(Hash(video)==videoHash,"External real MP4 untouched by profile restore");facts.Add(new{profile=directory,media,documents,document,revision,videoSha256=videoHash,pdfSha256=pdfHash,archiveSha256=backup.Sha256,previous=restored.PreviousProfile});
    }
    static async Task<(string Profile,string Archive,string Digest)> Basic(string root){
        string profile=Path.Combine(root,"profile"),archive=Path.Combine(root,"backup.mhbackup");await using(var p=new SqliteProfile(profile))await p.WriteAsync("org.example.feature","note","\"before\"");var inspected=ProfileRecovery.Backup(profile,archive,Build);return(profile,archive,inspected.Sha256);
    }
    static async Task Crash(string root){
        var fixture=await Basic(root);await using(var p=new SqliteProfile(fixture.Profile))await p.WriteAsync("org.example.feature","note","\"current not replaced\"");
        var start=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};if(string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath),"dotnet",StringComparison.OrdinalIgnoreCase))start.ArgumentList.Add(Assembly.GetEntryAssembly()!.Location);foreach(string a in new[]{"--profile-restore-crash",fixture.Profile,fixture.Archive,fixture.Digest})start.ArgumentList.Add(a);start.Environment["DOTNET_DbgEnableMiniDump"]="0";
        using var child=Process.Start(start)!;var output=child.StandardOutput.ReadToEndAsync();var errors=child.StandardError.ReadToEndAsync();await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));facts.Add(new{childExit=child.ExitCode,stdout=await output,stderr=await errors});Check(child.ExitCode==73&&!Directory.Exists(fixture.Profile),"Real child process terminated between original and staged directory publication");
        await using(var p=new SqliteProfile(fixture.Profile)){Check(p.RecoveredProfileRestore&&await p.ReadAsync("org.example.feature","note")=="\"current not replaced\"","Next profile open restores original rather than silently creating empty data");}
        var restored=ProfileRecovery.Restore(fixture.Archive,fixture.Profile,fixture.Digest);await using(var p=new SqliteProfile(fixture.Profile))Check(await p.ReadAsync("org.example.feature","note")=="\"before\""&&restored.PreviousProfile!=null,"User can retry the same verified backup after crash recovery");
    }
    static async Task Migration(string root){
        string directory=Path.Combine(root,"profile");await using(var old=new SqliteProfile(directory,SqliteProfile.Migrations.Take(3).ToArray()))await old.WriteAsync("org.example.feature","note","\"legacy schema3\"");
        await using(var current=new SqliteProfile(directory)){Check(await current.ReadAsync("org.example.feature","note")=="\"legacy schema3\"","Schema3 settings survive real transactional migration");}
        string backup=Directory.GetFiles(Path.Combine(directory,"backups"),"before-migration-v3-*.db").Single();using var db=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=backup,Mode=SqliteOpenMode.ReadOnly,Pooling=false}.ToString());db.Open();using var c=db.CreateCommand();c.CommandText="PRAGMA user_version";Check(Convert.ToInt32(c.ExecuteScalar())==3,"Pre-migration backup contains original schema3 database");c.CommandText="SELECT json FROM settings WHERE owner='org.example.feature' AND key='note'";Check(Convert.ToString(c.ExecuteScalar())=="\"legacy schema3\"","Pre-migration backup retains actual user content");
    }
    static async Task Future(string root){
        var fixture=await Basic(root);string path=Path.Combine(fixture.Profile,"profile.db");using(var db=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=path,Pooling=false}.ToString())){db.Open();using var c=db.CreateCommand();c.CommandText="PRAGMA user_version=999";c.ExecuteNonQuery();}string before=Hash(path);bool denied=false;try{await using var p=new SqliteProfile(fixture.Profile);}catch(InvalidDataException){denied=true;}Check(denied&&Hash(path)==before,"Future schema refused without rewriting original database");
    }
    static async Task Rejected(string root,string mode){
        var fixture=await Basic(root);string before=Hash(Path.Combine(fixture.Profile,"profile.db"));string accepted=fixture.Digest;
        if(mode=="digest")accepted=new string('0',64);
        else{
            using(var file=new FileStream(fixture.Archive,FileMode.Open,FileAccess.ReadWrite))using(var zip=new ZipArchive(file,ZipArchiveMode.Update)){
                string entry=mode=="traversal"?"../escape.txt":"profile.db";zip.GetEntry(entry)?.Delete();using var writer=new StreamWriter(zip.CreateEntry(entry).Open());writer.Write("Invalid replacement");
            }
            accepted=Hash(fixture.Archive);
        }
        bool denied=false;try{ProfileRecovery.Restore(fixture.Archive,fixture.Profile,accepted);}catch(InvalidDataException){denied=true;}Check(denied&&Hash(Path.Combine(fixture.Profile,"profile.db"))==before&&!File.Exists(Path.Combine(root,"escape.txt")),"Invalid backup rejected before target change: "+mode);await using var reopened=new SqliteProfile(fixture.Profile);Check(await reopened.ReadAsync("org.example.feature","note")=="\"before\"","Original profile remains readable after rejected restore");
    }
}
