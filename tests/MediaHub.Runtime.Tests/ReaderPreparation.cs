using System.Text;
using System.Text.Json;
using MediaHub.Infrastructure;

static partial class DocumentScenarios {
    // Fixture/catalog preparation only. Native acceptance is recorded separately
    // and must finish through the actual reader, rather than counting this CLI.
    internal static async Task PrepareReader(string root){
        if(!File.Exists(Path.Combine(root,"report.json")))throw new ArgumentException("Select the joint stage89 QA directory");
        var gui=Path.Combine(root,"gui");await using var profile=new SqliteProfile(Path.Combine(gui,"profile"));await using var docs=new DocumentLibrary(profile,Path.Combine(gui,"Documents"));var prepared=new List<object>();
        foreach(var name in new[]{"rotated-crop.pdf","encrypted.pdf","two-pages.pdf","embedded-font.pdf","scan.pdf","jpx.pdf"}){var bytes=await File.ReadAllBytesAsync(Path.Combine(root,"pdf-corpus",name));var info=await Import(docs,name,bytes);prepared.Add(new{name,info.Id,info.Preferred,sha=Hash(bytes)});}
        var text=string.Concat(Enumerable.Repeat("Длинный абзац: кириллица, переносы, 👩‍💻 и сохранение места. ",8000));
        var book="<?xml version='1.0' encoding='utf-8'?><FictionBook xmlns='http://www.gribuser.ru/xml/fictionbook/2.0'><description><title-info><book-title>Длинная глава — восстановление позиции</book-title></title-info></description><body><section id='main'><title><p>Длинная глава</p></title><p id='long'>"+text+"</p>"+string.Concat(Enumerable.Range(0,2000).Select(n=>"<p id='after"+n+"'>"+n+". Следующий абзац после длинного текста. Продолжаем чтение.</p>"))+"</section></body></FictionBook>";
        string source=Path.Combine(root,"long-chapter.fb2");var raw=Encoding.UTF8.GetBytes(book);if(!File.Exists(source))await File.WriteAllBytesAsync(source,raw);else if(Hash(await File.ReadAllBytesAsync(source))!=Hash(raw))throw new InvalidDataException("Existing QA source is frozen");var longDoc=await Import(docs,Path.GetFileName(source),raw);prepared.Add(new{name="long-chapter.fb2",longDoc.Id,longDoc.Preferred,sha=Hash(raw)});
        await File.WriteAllTextAsync(Path.Combine(root,"reader-prepared.json"),JsonSerializer.Serialize(prepared,new JsonSerializerOptions{WriteIndented=true}));Console.WriteLine("Prepared native QA catalog; no acceptance result recorded");
    }
}
