using System.Diagnostics;
using MediaHub.Infrastructure;
using Microsoft.Data.Sqlite;

static partial class DocumentScenarios {
    static async Task InitialImportCrash(string work){
        Directory.CreateDirectory(work);var source=Pdf().Concat("\n% initial import crash fixture\n"u8.ToArray()).ToArray();await File.WriteAllBytesAsync(Path.Combine(work,"source.pdf"),source);
        await using(var profile=new SqliteProfile(Path.Combine(work,"profile"))){await using var library=new DocumentLibrary(profile,Path.Combine(work,"Documents"));await Import(library,"Original.pdf",Pdf());}
        var start=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,RedirectStandardInput=true,RedirectStandardError=true};
        if(string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath),"dotnet",StringComparison.OrdinalIgnoreCase))start.ArgumentList.Add(typeof(DocumentScenarios).Assembly.Location);
        start.ArgumentList.Add("--stage89-import-crash-child");start.ArgumentList.Add(work);
        using(var child=Process.Start(start)??throw new InvalidOperationException("Import child launch")){
            try{
                await Until(()=>File.Exists(Path.Combine(work,"import-ready")),child);
                using var sql=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=Path.Combine(work,"profile/profile.db"),Pooling=false}.ToString());sql.Open();using var held=sql.BeginTransaction();await child.StandardInput.WriteLineAsync("commit");await child.StandardInput.FlushAsync();
                var journal=Path.Combine(work,"profile/documents/imports");await Until(()=>Directory.Exists(journal)&&Directory.EnumerateFiles(journal,"*.json").Any(),child);child.Kill(true);await child.WaitForExitAsync();held.Rollback();
            }finally{if(!child.HasExited){child.Kill(true);await child.WaitForExitAsync();}}
        }
        await using(var profile=new SqliteProfile(Path.Combine(work,"profile"))){
            await using var library=new DocumentLibrary(profile,Path.Combine(work,"Documents"));var docs=Ok(await library.ListAsync(Ct));Require(docs.Count==2,"Interrupted initial import recovered alongside original");var imported=docs.Single(d=>d.Title=="New root");Require((await Export(library,imported,imported.Preferred)).SequenceEqual(source),"Recovered import exact hash/content");Require(!Directory.EnumerateFiles(Path.Combine(work,"profile/documents/imports"),"*.json").Any(),"Completed import journal retired");
        }
        Require((await File.ReadAllBytesAsync(Path.Combine(work,"source.pdf"))).SequenceEqual(source),"Initial source preserved after actual process interruption");
    }
    public static async Task ImportCrashChild(string work){
        await using var profile=new SqliteProfile(Path.Combine(work,"profile"));await using var library=new DocumentLibrary(profile,Path.Combine(work,"Documents"));using var input=File.OpenRead(Path.Combine(work,"source.pdf"));var candidate=Ok(await library.StageImportAsync("New root.pdf",input,Ct));await File.WriteAllTextAsync(Path.Combine(work,"import-ready"),"ready");await Console.In.ReadLineAsync();Ok(await library.ImportAsync(candidate.Id,candidate.Digest,Ct));
    }
}
