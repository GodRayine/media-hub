using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;

namespace MediaHub.Infrastructure;

public sealed record ProfileBackupFile(long Bytes,string Sha256);
public sealed record ProfileBackupManifest(int Format,int Schema,string Version,string CreatedUtc,string Scope,Dictionary<string,ProfileBackupFile> Files);
public sealed record ProfileBackupInspection(string Sha256,ProfileBackupManifest Manifest);
public sealed record ProfileRestoreResult(string Profile,string? PreviousProfile,string Sha256,int Files);
public sealed class ProfileRestorePendingException(string profile):IOException("Прервано восстановление профиля. Папки сохранены. Не открывайте пустой профиль: проверьте файл журнала рядом с "+profile+" и верните прежнюю папку по инструкции восстановления.");

// Host maintenance entry, never an extension port. Requires a closed profile and
// keeps its original directory on restore. Media/Documents are separate ordinary
// data roots and must be preserved/backed up separately.
public static class ProfileRecovery {
    sealed record RestoreJournal(int Format,string Profile,string Stage,string? Previous);
    internal static Action<string>? RestoreCheckpoint;
    const long MaximumArchive=2L*1024*1024*1024,MaximumExpanded=8L*1024*1024*1024,MaximumFile=512L*1024*1024;
    const int MaximumFiles=50000,MaximumManifest=16*1024*1024;
    static readonly JsonSerializerOptions Json=new(){PropertyNamingPolicy=JsonNamingPolicy.CamelCase,WriteIndented=true,UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,MaxDepth=32};
    static string ProfilePath(string path){path=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));if(Path.GetDirectoryName(path)==null||Path.GetFileName(path).Length==0)throw new ArgumentException("Use a dedicated profile directory");NoLinks(path);return path;}
    public static FileStream MaintenanceLease(string profile){
        profile=ProfilePath(profile);string parent=Path.GetDirectoryName(profile)!;Directory.CreateDirectory(parent);
        return new FileStream(Path.Combine(parent,"."+Path.GetFileName(profile)+".mediahub-lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
    }
    static void NoLinks(string path){for(FileSystemInfo? at=Directory.Exists(path)?new DirectoryInfo(path):new System.IO.FileInfo(path);at!=null;at=at switch{DirectoryInfo d=>d.Parent,System.IO.FileInfo f=>f.Directory,_=>null})if(at.Exists&&(at.LinkTarget!=null||(at.Attributes&FileAttributes.ReparsePoint)!=0))throw new InvalidDataException("Linked backup/profile paths are forbidden");}
    static void SafeName(string name){
        if(name.Length is <1 or >240||name!=name.Normalize(NormalizationForm.FormC)||name.Contains('\\')||name.Any(c=>char.IsControl(c)||":*?\"<>|".Contains(c)))throw new InvalidDataException("Unsafe profile entry path");
        foreach(string part in name.Split('/')){string stem=part.Split('.')[0];if(part.Length is <1 or >100||part is "." or ".."||part.EndsWith(' ')||part.EndsWith('.')||stem.Equals("CON",StringComparison.OrdinalIgnoreCase)||stem.Equals("PRN",StringComparison.OrdinalIgnoreCase)||stem.Equals("AUX",StringComparison.OrdinalIgnoreCase)||stem.Equals("NUL",StringComparison.OrdinalIgnoreCase)||stem.Length==4&&(stem.StartsWith("COM",StringComparison.OrdinalIgnoreCase)||stem.StartsWith("LPT",StringComparison.OrdinalIgnoreCase))&&stem[3] is >= '1' and <= '9')throw new InvalidDataException("Unsafe profile entry segment");}
    }
    static bool Excluded(string relative)=>relative is "profile.lock" or "peer-identity.json" or "runtime.json" or "profile.db-wal" or "profile.db-shm" or "packages/store.lock" or "packages/boot.json"||relative.StartsWith("backups/",StringComparison.Ordinal)||relative.StartsWith("snapshots/",StringComparison.Ordinal)||relative.StartsWith("packages/staging/",StringComparison.Ordinal);
    static bool Hash(string value)=>value is {Length:64}&&value.All(char.IsAsciiHexDigit);
    static bool SamePath(string a,string b)=>Path.GetFullPath(a).Equals(Path.GetFullPath(b),OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal);
    static string JournalPath(string profile)=>Path.Combine(Path.GetDirectoryName(profile)!,"."+Path.GetFileName(profile)+".restore.json");
    static void CheckOwnedStage(string stage,string parent){if(!SamePath(Path.GetDirectoryName(Path.GetFullPath(stage))!,parent)||!Path.GetFileName(stage).StartsWith(".mediahub-restore-",StringComparison.Ordinal)||!Guid.TryParseExact(Path.GetFileName(stage)[".mediahub-restore-".Length..],"N",out _))throw new InvalidDataException("Invalid restore stage journal");NoLinks(stage);}
    static void WriteJournal(string path,RestoreJournal record){
        NoLinks(path);string temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{using(var file=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None)){JsonSerializer.Serialize(file,record,Json);file.Flush(true);}File.Move(temporary,path,false);}finally{if(File.Exists(temporary))File.Delete(temporary);}
    }
    // Called only while the stable parent maintenance lease is held. It prevents
    // creating a fresh empty profile after a process died between directory moves.
    public static bool RecoverInterrupted(string directory){
        string profile=ProfilePath(directory),journal=JournalPath(profile),parent=Path.GetDirectoryName(profile)!;if(!File.Exists(journal))return false;
        NoLinks(journal);if(new System.IO.FileInfo(journal).Length>16384)throw new ProfileRestorePendingException(profile);
        RestoreJournal record;
        try{using var doc=JsonDocument.Parse(File.ReadAllBytes(journal),new JsonDocumentOptions{MaxDepth=8});UniqueJson(doc.RootElement);record=doc.RootElement.Deserialize<RestoreJournal>(Json)??throw new InvalidDataException();
            if(record.Format!=1||!SamePath(record.Profile,profile))throw new InvalidDataException();CheckOwnedStage(record.Stage,parent);
            if(record.Previous!=null){if(!SamePath(Path.GetDirectoryName(record.Previous)!,parent)||!System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(record.Previous),"^"+System.Text.RegularExpressions.Regex.Escape(Path.GetFileName(profile))+@"\.before-restore-\d{8}-\d{6}-[a-f0-9]{32}$"))throw new InvalidDataException();NoLinks(record.Previous);}
        }catch(Exception e)when(e is not OutOfMemoryException){throw new ProfileRestorePendingException(profile);}
        bool target=Directory.Exists(profile),stage=Directory.Exists(record.Stage),previous=record.Previous!=null&&Directory.Exists(record.Previous);
        if(target){
            if(stage&&previous)throw new ProfileRestorePendingException(profile); // Never overwrite an unknown concurrently created target.
            ValidateDatabase(Path.Combine(profile,"profile.db"));File.Delete(journal);if(stage)CleanOwned(record.Stage,parent,".mediahub-restore-");return true;
        }
        if(previous){Directory.Move(record.Previous!,profile);File.Delete(journal);if(stage)CleanOwned(record.Stage,parent,".mediahub-restore-");return true;}
        if(record.Previous==null&&stage){ValidateDatabase(Path.Combine(record.Stage,"profile.db"));Directory.Move(record.Stage,profile);File.Delete(journal);return true;}
        throw new ProfileRestorePendingException(profile);
    }
    static string Digest(Stream file){file.Position=0;string digest=Convert.ToHexString(SHA256.HashData(file));file.Position=0;return digest;}
    static int ValidateDatabase(string path){using var db=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=path,Mode=SqliteOpenMode.ReadOnly,Pooling=false}.ToString());db.Open();using var c=db.CreateCommand();c.CommandText="PRAGMA application_id";if(Convert.ToInt32(c.ExecuteScalar())!=1296586050)throw new InvalidDataException("Foreign profile database");c.CommandText="PRAGMA user_version";int schema=Convert.ToInt32(c.ExecuteScalar());if(schema is <1 or >SqliteProfile.SchemaVersion)throw new InvalidDataException("Unsupported profile schema");c.CommandText="PRAGMA integrity_check";if(Convert.ToString(c.ExecuteScalar())!="ok")throw new InvalidDataException("Profile database is corrupt");return schema;}
    static IEnumerable<string> ProfileFiles(string profile){
        var pending=new Stack<string>();pending.Push(profile);int directories=0;
        while(pending.TryPop(out var folder)){
            NoLinks(folder);if(++directories>MaximumFiles)throw new InvalidDataException("Profile directory quota");
            foreach(var path in Directory.EnumerateFileSystemEntries(folder).Order(StringComparer.Ordinal)){
                NoLinks(path);string relative=Path.GetRelativePath(profile,path).Replace(Path.DirectorySeparatorChar,'/');
                if(Excluded(relative)||Excluded(relative+"/"))continue;
                if(Directory.Exists(path))pending.Push(path);else yield return path;
            }
        }
    }
    static void CleanOwned(string path,string parent,string prefix){
        if(Path.GetDirectoryName(Path.GetFullPath(path))!=Path.GetFullPath(parent)||!Path.GetFileName(path).StartsWith(prefix,StringComparison.Ordinal)||!Guid.TryParseExact(Path.GetFileName(path)[prefix.Length..],"N",out _))throw new InvalidOperationException("Not an owned maintenance directory");
        if(!Directory.Exists(path))return;NoLinks(path);foreach(var item in Directory.EnumerateFileSystemEntries(path,"*",SearchOption.AllDirectories))NoLinks(item);Directory.Delete(path,true);
    }
    public static ProfileBackupInspection Backup(string directory,string output,string version){
        string profile=ProfilePath(directory);output=Path.GetFullPath(output);NoLinks(output);
        if(!output.EndsWith(".mhbackup",StringComparison.OrdinalIgnoreCase)||File.Exists(output)||Path.GetRelativePath(profile,output) is var relative&&!relative.StartsWith(".."+Path.DirectorySeparatorChar,StringComparison.Ordinal)&&!Path.IsPathRooted(relative))throw new InvalidDataException("Choose a new .mhbackup file outside the profile");
        using var maintenance=MaintenanceLease(profile);RecoverInterrupted(profile);using var lease=new FileStream(Path.Combine(profile,"profile.lock"),FileMode.Open,FileAccess.ReadWrite,FileShare.None);
        int schema=ValidateDatabase(Path.Combine(profile,"profile.db"));string parent=Path.GetDirectoryName(output)!;Directory.CreateDirectory(parent);string prefix=".mediahub-backup-",work=Path.Combine(parent,prefix+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(work);
        string temporary=Path.Combine(work,"backup.zip");
        try{
            string snapshot=Path.Combine(work,"profile.db");
            using(var source=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=Path.Combine(profile,"profile.db"),Mode=SqliteOpenMode.ReadOnly,Pooling=false}.ToString()))using(var target=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=snapshot,Pooling=false}.ToString())){source.Open();target.Open();source.BackupDatabase(target);}
            var files=new Dictionary<string,ProfileBackupFile>(StringComparer.Ordinal);long expanded=0;var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using(var destination=new FileStream(temporary,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
                using(var zip=new ZipArchive(destination,ZipArchiveMode.Create,true)){
                    foreach(var original in ProfileFiles(profile)){
                        NoLinks(original);string name=Path.GetRelativePath(profile,original).Replace(Path.DirectorySeparatorChar,'/');if(Excluded(name))continue;SafeName(name);
                        if(!seen.Add(name)||files.Count>=MaximumFiles)throw new InvalidDataException("Profile file count/case collision limit");
                        string input=name=="profile.db"?snapshot:original;using var file=new FileStream(input,FileMode.Open,FileAccess.Read,FileShare.Read);
                        if(file.Length>MaximumFile||(expanded+=file.Length)>MaximumExpanded)throw new InvalidDataException("Profile backup quota exceeded");
                        string hash=Digest(file);long length=file.Length;var entry=zip.CreateEntry(name,CompressionLevel.Fastest);using(var stream=entry.Open())file.CopyTo(stream);if(file.Position!=length)throw new IOException("Profile file changed during backup");
                        files.Add(name,new(length,hash));if(destination.Position>MaximumArchive)throw new InvalidDataException("Compressed profile backup exceeds2GiB");
                    }
                    if(!files.ContainsKey("profile.db"))throw new InvalidDataException("Missing profile database");
                    var manifest=new ProfileBackupManifest(1,schema,version,DateTimeOffset.UtcNow.ToString("O"),"Profile only. Media/Documents and protected OS keys excluded. Restore disables external modules, pauses unfinished downloads and clears peer trust.",files);
                    byte[] metadata=JsonSerializer.SerializeToUtf8Bytes(manifest,Json);if(metadata.Length>MaximumManifest)throw new InvalidDataException("Backup manifest quota");using var manifestStream=zip.CreateEntry("backup.json",CompressionLevel.Fastest).Open();manifestStream.Write(metadata);
                }
                destination.Flush(true);
            }
            var inspected=Inspect(temporary);File.Move(temporary,output,false);return inspected;
        }finally{CleanOwned(work,parent,prefix);}
    }
    static void Preflight(FileStream file){
        if(file.Length<22||file.Length>MaximumArchive)throw new InvalidDataException("Invalid backup archive size");int count=(int)Math.Min(file.Length,65557);byte[] tail=new byte[count];file.Position=file.Length-count;file.ReadExactly(tail);int at=-1;
        for(int i=tail.Length-22;i>=0;i--)if(BinaryPrimitives.ReadUInt32LittleEndian(tail.AsSpan(i,4))==0x06054b50&&i+22+BinaryPrimitives.ReadUInt16LittleEndian(tail.AsSpan(i+20,2))==tail.Length){at=i;break;}
        if(at<0)throw new InvalidDataException("Missing ZIP directory");var end=tail.AsSpan(at);
        int entries=BinaryPrimitives.ReadUInt16LittleEndian(end[10..]);uint bytes=BinaryPrimitives.ReadUInt32LittleEndian(end[12..]),offset=BinaryPrimitives.ReadUInt32LittleEndian(end[16..]);
        if(BinaryPrimitives.ReadUInt16LittleEndian(end[4..])!=0||BinaryPrimitives.ReadUInt16LittleEndian(end[6..])!=0||BinaryPrimitives.ReadUInt16LittleEndian(end[8..])!=entries||entries is <2 or >MaximumFiles+1||bytes>32*1024*1024||(long)offset+bytes!=file.Length-count+at)throw new InvalidDataException("Unsupported ZIP directory/ZIP64 or metadata quota");file.Position=0;
    }
    static ProfileBackupInspection Verify(FileStream file,string? extract){
        Preflight(file);string digest=Digest(file);using var zip=new ZipArchive(file,ZipArchiveMode.Read,true);var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);long expanded=0;
        foreach(var entry in zip.Entries){SafeName(entry.FullName);if(!paths.Add(entry.FullName)||entry.Length>MaximumFile||(expanded+=entry.Length)>MaximumExpanded||((entry.ExternalAttributes>>16)&0xf000)==0xa000||((FileAttributes)(entry.ExternalAttributes&0xffff)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Unsafe backup inventory");}
        var metadata=zip.GetEntry("backup.json")??throw new InvalidDataException("Missing backup manifest");if(metadata.Length>MaximumManifest)throw new InvalidDataException("Backup manifest quota");
        ProfileBackupManifest manifest;using(var input=metadata.Open())using(var buffer=new MemoryStream()){
            byte[] chunk=new byte[32768];int n;while((n=input.Read(chunk))>0){if(buffer.Length+n>MaximumManifest)throw new InvalidDataException("Backup manifest quota");buffer.Write(chunk,0,n);}using var doc=JsonDocument.Parse(buffer.ToArray(),new JsonDocumentOptions{MaxDepth=32});UniqueJson(doc.RootElement);manifest=doc.RootElement.Deserialize<ProfileBackupManifest>(Json)??throw new InvalidDataException("Invalid backup manifest");
        }
        if(manifest.Format!=1||manifest.Schema is <1 or >SqliteProfile.SchemaVersion||manifest.Files==null||manifest.Files.Count>MaximumFiles||!manifest.Files.ContainsKey("profile.db")||manifest.Files.ContainsKey("backup.json")||manifest.Files.Count+1!=zip.Entries.Count||manifest.Files.Any(p=>p.Value.Bytes<0||p.Value.Bytes>MaximumFile||!Hash(p.Value.Sha256)||Excluded(p.Key)))throw new InvalidDataException("Incompatible backup schema/inventory");
        foreach(var entry in zip.Entries.Where(e=>e.FullName!="backup.json")){
            if(!manifest.Files.TryGetValue(entry.FullName,out var expected)||entry.Length!=expected.Bytes)throw new InvalidDataException("Backup inventory mismatch");
            using var input=entry.Open();using var sha=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);byte[] chunk=new byte[65536];long length=0;int n;FileStream? target=null;
            try{
                if(extract!=null){string path=Path.Combine(extract,entry.FullName.Replace('/',Path.DirectorySeparatorChar));Directory.CreateDirectory(Path.GetDirectoryName(path)!);target=new(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);}
                while((n=input.Read(chunk))>0){if((length+=n)>expected.Bytes)throw new InvalidDataException("Backup decompression exceeds declared size");sha.AppendData(chunk,0,n);target?.Write(chunk,0,n);}
                if(length!=expected.Bytes||!Convert.ToHexString(sha.GetHashAndReset()).Equals(expected.Sha256,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Backup SHA256 mismatch");target?.Flush(true);
            }finally{target?.Dispose();}
        }
        if(Digest(file)!=digest)throw new IOException("Backup changed during verification");return new(digest,manifest);
    }
    public static ProfileBackupInspection Inspect(string input){NoLinks(Path.GetFullPath(input));using var file=new FileStream(input,FileMode.Open,FileAccess.Read,FileShare.Read);return Verify(file,null);}
    public static ProfileRestoreResult Restore(string input,string directory,string acceptedSha256){
        string profile=ProfilePath(directory),parent=Path.GetDirectoryName(profile)!,prefix=".mediahub-restore-",stage=Path.Combine(parent,prefix+Guid.NewGuid().ToString("N"));string? previous=null;
        using var maintenance=MaintenanceLease(profile);RecoverInterrupted(profile);FileStream? legacyLease=File.Exists(Path.Combine(profile,"profile.lock"))?new(Path.Combine(profile,"profile.lock"),FileMode.Open,FileAccess.ReadWrite,FileShare.None):null;
        string journal=JournalPath(profile);bool journalWritten=false;
        Directory.CreateDirectory(stage);
        try{
            NoLinks(Path.GetFullPath(input));ProfileBackupInspection verified;using(var file=new FileStream(input,FileMode.Open,FileAccess.Read,FileShare.Read)){
                if(!Hash(acceptedSha256)||!Digest(file).Equals(acceptedSha256,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Confirm the exact backup SHA256");verified=Verify(file,stage);
            }
            if(ValidateDatabase(Path.Combine(stage,"profile.db"))!=verified.Manifest.Schema)throw new InvalidDataException("Backup schema metadata mismatch");Sanitize(stage);
            // Protected keys never travel in an archive. Retain only this target's
            // existing public reference; old peer permissions are always cleared.
            string identity=Path.Combine(profile,"peer-identity.json");if(File.Exists(identity)){NoLinks(identity);if(new System.IO.FileInfo(identity).Length>16384)throw new InvalidDataException("Invalid target identity reference");File.Copy(identity,Path.Combine(stage,"peer-identity.json"),false);}
            legacyLease?.Dispose();legacyLease=null;
            if(Directory.Exists(profile)){previous=Path.Combine(parent,Path.GetFileName(profile)+".before-restore-"+DateTimeOffset.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N"));NoLinks(profile);}
            WriteJournal(journal,new(1,profile,stage,previous));journalWritten=true;RestoreCheckpoint?.Invoke("prepared");
            if(previous!=null)Directory.Move(profile,previous);RestoreCheckpoint?.Invoke("old-moved");
            Directory.Move(stage,profile);RestoreCheckpoint?.Invoke("new-published");File.Delete(journal);journalWritten=false;
            return new(profile,previous,verified.Sha256,verified.Manifest.Files.Count);
        }catch{
            legacyLease?.Dispose();legacyLease=null;
            if(journalWritten){
                try{
                    if(previous!=null&&!Directory.Exists(profile)&&Directory.Exists(previous))Directory.Move(previous,profile);
                    if(Directory.Exists(profile)&&Directory.Exists(stage)&&(previous==null||!Directory.Exists(previous))){File.Delete(journal);journalWritten=false;}
                }catch(Exception e)when(e is not OutOfMemoryException){ /* Preserve all directories and journal for the next guarded recovery. */ }
            }
            throw;
        }finally{legacyLease?.Dispose();if(!journalWritten)CleanOwned(stage,parent,prefix);}
    }
    static void UniqueJson(JsonElement value){if(value.ValueKind==JsonValueKind.Object){var names=new HashSet<string>();foreach(var p in value.EnumerateObject()){if(!names.Add(p.Name))throw new InvalidDataException("Duplicate backup JSON field");UniqueJson(p.Value);}}else if(value.ValueKind==JsonValueKind.Array)foreach(var item in value.EnumerateArray())UniqueJson(item);}
    static void Sanitize(string root){
        using(var db=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=Path.Combine(root,"profile.db"),Pooling=false}.ToString())){
            db.Open();using var tx=db.BeginTransaction();using var c=db.CreateCommand();c.Transaction=tx;c.CommandText="SELECT name FROM sqlite_master WHERE type='table'";var tables=new HashSet<string>();using(var reader=c.ExecuteReader())while(reader.Read())tables.Add(reader.GetString(0));
            foreach(string table in new[]{"peer_state","peer_receipts"})if(tables.Contains(table)){c.CommandText="DELETE FROM "+table;c.ExecuteNonQuery();}
            if(tables.Contains("download_state")){
                c.CommandText="SELECT json FROM download_state WHERE id=1";if(c.ExecuteScalar() is string json){var node=JsonNode.Parse(json)??throw new InvalidDataException("Invalid download state");if(node["Jobs"] is not JsonArray jobs)throw new InvalidDataException("Invalid download jobs");foreach(var job in jobs){if(job==null)throw new InvalidDataException("Invalid job");int status=job["Status"]!.GetValue<int>();if(!Enum.IsDefined(typeof(MediaHub.Application.Contracts.JobState),status))throw new InvalidDataException("Unknown job state");if(status is not (4 or 9 or 11)){job["Status"]=6;job["Revision"]=checked(job["Revision"]!.GetValue<long>()+1);}}
                    c.CommandText="UPDATE download_state SET json=$json WHERE id=1";c.Parameters.AddWithValue("$json",node.ToJsonString());c.ExecuteNonQuery();c.Parameters.Clear();}
            }
            c.CommandText="INSERT INTO host_state VALUES('clean_shutdown','1') ON CONFLICT(key) DO UPDATE SET value='1'";c.ExecuteNonQuery();
            c.CommandText="INSERT INTO settings VALUES('host','restore-notice',$notice,1) ON CONFLICT(owner,key) DO UPDATE SET json=$notice,revision=revision+1";c.Parameters.AddWithValue("$notice",JsonSerializer.Serialize("Профиль восстановлен. Проверьте и включите расширения; загрузки приостановлены. Связи с устройствами нужно настроить заново."));c.ExecuteNonQuery();tx.Commit();
        }
        string index=Path.Combine(root,"packages/index.json");if(File.Exists(index)){
            if(new System.IO.FileInfo(index).Length>1024*1024)throw new InvalidDataException("Package index quota");var value=JsonNode.Parse(File.ReadAllText(index))??throw new InvalidDataException("Invalid package index");if(value["format"]?.GetValue<int>()!=1||value["packages"] is not JsonArray packages)throw new InvalidDataException("Invalid package index");foreach(var package in packages){if(package==null)throw new InvalidDataException("Invalid installed package");package["enabled"]=false;package["notice"]="Восстановлено из резервной копии. Проверьте пакет перед включением.";}File.WriteAllText(index,value.ToJsonString(Json));
        }
    }
}
