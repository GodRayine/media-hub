using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using KillerPdf.Engine.Authoring;
using KillerPdf.Engine.Documents;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure;
using Microsoft.Data.Sqlite;

static partial class DocumentScenarios {
    static readonly CancellationToken Ct=CancellationToken.None;
    static void Require(bool value,string message){if(!value)throw new InvalidOperationException(message);}
    static T Ok<T>(Result<T> result)=>result.Success?result.Value!:throw new InvalidOperationException(result.Error!.Code+": "+result.Error.Message);
    static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
    static byte[] Pdf()=>new PdfDocumentBuilder().AddPage(612,792,new PdfContentStreamBuilder().BeginText().SetFont(PdfStandardFont.Helvetica,16).MoveText(72,700).ShowLatin1Text("Media Hub legal original reader fixture").EndText()).Build();
    static byte[] Epub(){
        using var buffer=new MemoryStream();using(var zip=new ZipArchive(buffer,ZipArchiveMode.Create,true)){
            void Add(string path,string text){using var writer=new StreamWriter(zip.CreateEntry(path).Open(),new UTF8Encoding(false));writer.Write(text);}
            Add("mimetype","application/epub+zip");Add("META-INF/container.xml","<container><rootfiles><rootfile full-path='EPUB/package.opf'/></rootfiles></container>");
            Add("EPUB/package.opf","<package><metadata><title>Книга EPUB — собственная фикстура</title></metadata><manifest><item id='one' href='text/one.xhtml' media-type='application/xhtml+xml'/><item id='two' href='text/two.xhtml' media-type='application/xhtml+xml'/><item id='css' href='style.css' media-type='text/css'/><item id='png' href='cover.png' media-type='image/png'/></manifest><spine><itemref idref='one'/><itemref idref='two'/></spine></package>");
            Add("EPUB/style.css",".accent{font-style:italic;font-weight:700;color:#205a96} h1{text-align:center}");
            Add("EPUB/text/one.xhtml","<!DOCTYPE html><html><head><link rel='stylesheet' href='../style.css'/></head><body><h1>Первая глава</h1><p id='begin' class='accent'>Кириллица и &nbsp; Unicode 日本語. <a href='two.xhtml#note'>Сноска</a>.</p><img src='../cover.png' alt='Оригинальная иллюстрация'/>"+string.Concat(Enumerable.Range(0,45).Select(i=>"<p id='para"+i+"'>"+i+". "+string.Concat(Enumerable.Repeat("Текст для чтения с переносами и сохранением позиции. ",8))+"</p>"))+"<script>RUN_FORBIDDEN</script><iframe src='https://invalid.example/'/></body></html>");
            Add("EPUB/text/two.xhtml","<html><body><h2>Примечания</h2><p id='note'>Текст сноски. <a href='one.xhtml#begin'>Назад</a></p></body></html>");
            using var image=zip.CreateEntry("EPUB/cover.png").Open();image.Write(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII="));
        }return buffer.ToArray();
    }
    static byte[] Fb2()=>Encoding.UTF8.GetBytes("<?xml version='1.0' encoding='utf-8'?><FictionBook xmlns='http://www.gribuser.ru/xml/fictionbook/2.0' xmlns:l='http://www.w3.org/1999/xlink'><description><title-info><book-title>Книга FB2 — собственная фикстура</book-title></title-info></description><body><section id='main'><title><p>Первая глава FB2</p></title><p id='start'>Кириллица <emphasis>курсив</emphasis> <strong>жирный</strong> <a l:href='#note'>сноска</a>.</p>"+string.Concat(Enumerable.Range(0,45).Select(i=>"<p id='text"+i+"'>"+string.Concat(Enumerable.Repeat("Строки книги для проверки переноса и позиции. ",8))+"</p>"))+"<image l:href='#cover'/></section></body><body name='notes'><section id='note'><title><p>Сноска</p></title><p>Примечание FB2.</p></section></body><binary id='cover' content-type='image/png'>iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+jRZkAAAAASUVORK5CYII=</binary></FictionBook>");
    static async Task<DocumentInfo> Import(DocumentLibrary library,string name,byte[] bytes){
        using var stream=new MemoryStream(bytes);var candidate=Ok(await library.StageImportAsync(name,stream,Ct));Require(candidate.Bytes==bytes.Length&&candidate.Sha256==Hash(bytes)&&candidate.Blockers.Count==0,"Preview size/hash");return Ok(await library.ImportAsync(candidate.Id,candidate.Digest,Ct));
    }
    static async Task<byte[]> Export(DocumentLibrary library,DocumentInfo item,Guid revision){using var stream=new MemoryStream();Ok(await library.ExportAsync(item.Id,revision,stream,Ct));return stream.ToArray();}
    public static async Task Run(string root,string scenario){
        var selected=scenario.Split(':');string id=selected[0],variant=selected.Length>1?selected[1]:"technical";
        var reportPath=Path.Combine(root,"report.json");var report=JsonNode.Parse(await File.ReadAllTextAsync(reportPath))!.AsObject();var executions=report["executions"]!.AsArray();Require(executions.Count<report["maximumExecutions"]!.GetValue<int>(),"Execution budget");
        Require(!executions.Any(e=>e!["status"]!.GetValue<string>()=="running"),"Another scenario is running");
        Require(report["scenarios"]!.AsArray().Any(s=>s!["id"]!.GetValue<string>()==id&&s["variants"]!.AsArray().Any(v=>v!.GetValue<string>()==variant)),"Planned scenario/variant");
        var execution=new JsonObject{["id"]=id,["variant"]=variant,["started"]=DateTimeOffset.UtcNow.ToString("O"),["status"]="running",["build"]=typeof(SqliteProfile).Assembly.GetName().Version!.ToString(),["hostSha256"]=Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(typeof(DocumentScenarios).Assembly.Location))),["environment"]=System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription};executions.Add(execution);report["status"]="running";await File.WriteAllTextAsync(reportPath,report.ToJsonString(new JsonSerializerOptions{WriteIndented=true}));
        execution["number"]=executions.Count;
        var work=Path.Combine(root,scenario.Replace(':','-')+"-"+executions.Count);Directory.CreateDirectory(work);
        try{
            object proof=scenario switch{"D01"=>await Catalog(work),"D03"=>await Revisions(work),"D06:pdf-corpus"=>await PdfCorpus(work),"D06:book-corpus"=>await BookCorpus(work),"N07"=>await Journal(work),"N02:technical-tls"=>await PeerSecurity(work),"N02:windows-node"=>await PeerNodeSecurity(work),"N02:lan-discovery"=>await PeerLanDiscovery(work),_=>throw new ArgumentException("Select a supported named scenario only")};
            await File.WriteAllTextAsync(Path.Combine(work,"evidence.json"),JsonSerializer.Serialize(proof,new JsonSerializerOptions{WriteIndented=true}));execution["status"]="passed";execution["evidence"]=Path.GetRelativePath(root,Path.Combine(work,"evidence.json"));Console.WriteLine(scenario+" PASS "+work);
        }catch(Exception e){execution["status"]="failed";execution["error"]=e.ToString();Console.Error.WriteLine(e);Environment.ExitCode=1;}
        finally{execution["finished"]=DateTimeOffset.UtcNow.ToString("O");await File.WriteAllTextAsync(reportPath,report.ToJsonString(new JsonSerializerOptions{WriteIndented=true}));}
    }
    static async Task<object> Catalog(string work){
        var profilePath=Path.Combine(work,"profile");Directory.CreateDirectory(profilePath);
        // A genuine old schema, then a new process-independent connection upgrades it.
        await using(var old=new SqliteProfile(profilePath,SqliteProfile.Migrations.Take(3).ToArray()))await old.WriteAsync("host","preserve","\"сохранено\"");
        var originals=new Dictionary<string,byte[]>{{"Проверка.pdf",Pdf()},{"Книга.epub",Epub()},{"Книга.fb2",Fb2()}};
        foreach(var file in originals)await File.WriteAllBytesAsync(Path.Combine(work,file.Key),file.Value);
        var ids=new List<Guid>();
        await using(var profile=new SqliteProfile(profilePath)){
            Require(await profile.ReadAsync("host","preserve")=="\"сохранено\""&&Directory.GetFiles(Path.Combine(profilePath,"backups")).Length==1,"Migration data/backup");
            await using var library=new DocumentLibrary(profile,Path.Combine(work,"Documents"));
            foreach(var file in originals){var doc=await Import(library,file.Key,file.Value);ids.Add(doc.Id);Require((await Export(library,doc,doc.Preferred)).SequenceEqual(file.Value),"Original copy");var duplicate=await Import(library,file.Key,file.Value);Require(duplicate.Id==doc.Id,"Duplicate identity");
                var page=Ok(await library.ReadAsync(doc.Id,doc.Preferred,0,800,null,Ct));Require(page.Sections>=1,"Readable section");
                if(doc.Format=="pdf")Require(page.Raster!=null&&page.Raster.Bgra.Any(b=>b is >0 and <245)&&page.Words.Any(w=>w.Text=="Media"),"PDF real raster/text");
                else{Require(page.Blocks.Any(b=>b.Text.Contains("Кириллица"))&&!page.Blocks.Any(b=>b.Text.Contains("RUN_FORBIDDEN")),"Safe native book text");var link=page.Blocks.SelectMany(b=>b.Spans).First(s=>s.Target!=null).Target!;Require(link.StartsWith("s:1:"),"Footnote section target");var image=page.Blocks.First(b=>b.Image!=null);Require(Ok(await library.ImageAsync(doc.Id,doc.Preferred,image.Image!,Ct)).Length>0,"Actual image resource");}
                var found=Ok(await library.SearchAsync(doc.Id,doc.Preferred,doc.Format=="pdf"?"Media":"Кириллица",null,Ct));Require(found.Count>0,"Search result");
                var position=new ReadingPosition(doc.Preferred,0,page.Blocks.FirstOrDefault()?.Id??"",4,1.3);Ok(await library.PositionAsync(doc.Id,position,Ct));doc=Ok(await library.GetAsync(doc.Id,Ct));Ok(await library.BookmarkAsync(doc.Id,doc.Version,new(Guid.NewGuid(),"Моя закладка",position),false,Ct));
            }Require(Ok(await library.ListAsync(Ct)).Count==3,"Exactly three real documents");
        }
        await using(var profile=new SqliteProfile(profilePath)){await using var library=new DocumentLibrary(profile,Path.Combine(work,"Documents"));var docs=Ok(await library.ListAsync(Ct));Require(docs.All(d=>d.Bookmarks.Count==1&&d.Position is {Offset:4,Scale:1.3})&&docs.Select(d=>d.Id).ToHashSet().SetEquals(ids),"Reopen catalog/bookmarks/semantic locator");}
        foreach(var file in originals)Require(Hash(await File.ReadAllBytesAsync(Path.Combine(work,file.Key)))==Hash(file.Value),"Source preserved");
        return new{scenario="D01",passed=true,ids,schema=SqliteProfile.SchemaVersion,originals=originals.ToDictionary(f=>f.Key,f=>Hash(f.Value)),migration="schema3→4 with backup and setting preserved",scope="Actual import/duplicate/read/search/illustration/position/bookmark/reopen, not UI qualification"};
    }
    static async Task<object> Revisions(string work){
        await InitialImportCrash(work+"-initial");
        var bytes=Pdf();var profilePath=Path.Combine(work,"profile");Guid id,basis;Guid[] retained;
        await using(var profile=new SqliteProfile(profilePath)){
            await using var library=new DocumentLibrary(profile,Path.Combine(work,"Documents"));var original=await Import(library,"Original.pdf",bytes);id=original.Id;basis=original.Preferred;
            var first=Ok(await library.SavePdfAsync(new(Guid.NewGuid(),original.Version),id,basis,[new("note",0,null,"Первая ветвь 日本語 🎬",.2,.2,.04,.04)],false,null,Ct));
            var stale=await library.SavePdfAsync(new(Guid.NewGuid(),original.Version),id,basis,[new("note",0,null,"Вторая ветвь",.4,.4,.04,.04)],false,null,Ct);Require(!stale.Success&&stale.Error!.Code=="conflict","Stale save denied");
            var second=Ok(await library.SavePdfAsync(new(Guid.NewGuid(),original.Version),id,basis,[new("note",0,null,"Вторая ветвь",.4,.4,.04,.04)],true,null,Ct));Require(second.Heads.Count==2&&second.Heads.Contains(first.Preferred)&&second.Heads.Contains(second.Preferred),"Concurrent heads");
            foreach(var head in second.Heads){var pdf=await Export(library,second,head);Require(pdf.AsSpan(0,bytes.Length).SequenceEqual(bytes)&&PdfCommentReader.Read(PdfDocument.Open(pdf)).Count==1,"Both branches remain ordinary readable PDF");}
            var merged=Ok(await library.PreferAsync(id,second.Version,first.Preferred,true,Ct));Require(merged.Heads.Count==1&&merged.Revisions.Single(r=>r.Id==merged.Preferred).Parents.ToHashSet().SetEquals(second.Heads),"Explicit resolution retains both parents");retained=merged.Revisions.Select(r=>r.Id).ToArray();
        }
        var start=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,RedirectStandardInput=true,RedirectStandardError=true};
        if(string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath),"dotnet",StringComparison.OrdinalIgnoreCase))start.ArgumentList.Add(typeof(DocumentScenarios).Assembly.Location);
        start.ArgumentList.Add("--stage89-doc-crash-child");start.ArgumentList.Add(work);
        using(var child=Process.Start(start)??throw new InvalidOperationException("Child launch")){
            try{
                await Until(()=>File.Exists(Path.Combine(work,"child-ready")),child);
                using var sql=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=Path.Combine(profilePath,"profile.db"),Pooling=false}.ToString());sql.Open();using var held=sql.BeginTransaction();await child.StandardInput.WriteLineAsync("save");await child.StandardInput.FlushAsync();
                var pending=Path.Combine(work,"Documents",id.ToString("N"),".pending");await Until(()=>Directory.Exists(pending)&&Directory.EnumerateFiles(pending,"*.json").Any(),child);child.Kill(true);await child.WaitForExitAsync();held.Rollback();
            }finally{if(!child.HasExited){child.Kill(true);await child.WaitForExitAsync();}}
        }
        await using(var profile=new SqliteProfile(profilePath)){
            Require(profile.RecoveredUncleanShutdown,"Real process interruption detected");await using var library=new DocumentLibrary(profile,Path.Combine(work,"Documents"));var recovered=Ok(await library.GetAsync(id,Ct));Require(recovered.Revisions.Count==retained.Length+1&&retained.All(r=>recovered.Revisions.Any(v=>v.Id==r)),"Pending revision recovered without losing history");
            var restored=await Export(library,recovered,recovered.Preferred);Require(PdfCommentReader.ExportText(PdfDocument.Open(restored)).Contains("После прерывания"),"Recovered ordinary PDF readback");Require((await Export(library,recovered,basis)).SequenceEqual(bytes),"Immutable root retained after crash");
            return new{scenario="D03",passed=true,id,basis,retained,recovered=recovered.Revisions.Select(r=>new{r.Id,r.Sha256,r.Parents}),actualCrash=true,scope="Two branches, stale denial, explicit DAG resolution and real process termination between durable PDF journal and SQLite commit"};
        }
    }
    static async Task Until(Func<bool> condition,Process child){using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(15));while(!condition()){if(child.HasExited)throw new InvalidOperationException("Child exited: "+await child.StandardError.ReadToEndAsync());await Task.Delay(20,deadline.Token);}}
    public static async Task CrashChild(string work){
        await using var profile=new SqliteProfile(Path.Combine(work,"profile"));await using var library=new DocumentLibrary(profile,Path.Combine(work,"Documents"));var doc=Ok(await library.ListAsync(Ct)).Single();await File.WriteAllTextAsync(Path.Combine(work,"child-ready"),"ready");await Console.In.ReadLineAsync();
        Ok(await library.SavePdfAsync(new(Guid.NewGuid(),doc.Version),doc.Id,doc.Preferred,[new("note",0,null,"После прерывания",.6,.6,.04,.04)],false,null,Ct));
    }
}
