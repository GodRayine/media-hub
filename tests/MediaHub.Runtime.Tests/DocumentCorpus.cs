using System.Text.Json;
using System.Text;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Buffers.Binary;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure;

static partial class DocumentScenarios {
    static int DarkPixels(ReaderPage page,PdfWord word){
        var image=page.Raster!;int left=Math.Clamp((int)(word.X*image.Width),0,image.Width),right=Math.Clamp((int)Math.Ceiling((word.X+word.Width)*image.Width),0,image.Width);
        int top=Math.Clamp((int)(word.Y*image.Height),0,image.Height),bottom=Math.Clamp((int)Math.Ceiling((word.Y+word.Height)*image.Height),0,image.Height),count=0;
        for(int y=top;y<bottom;y++)for(int x=left;x<right;x++){int offset=(y*image.Width+x)*4;if(image.Bgra[offset]<180&&image.Bgra[offset+1]<180&&image.Bgra[offset+2]<180&&image.Bgra[offset+3]>0)count++;}return count;
    }
    static async Task<object> PdfCorpus(string work){
        var fixtures=Path.Combine(Path.GetDirectoryName(work)!,"pdf-corpus");var results=new List<object>();
        await using var profile=new SqliteProfile(Path.Combine(work,"profile"));await using var library=new DocumentLibrary(profile,Path.Combine(work,"Documents"));
        library.Diagnostic=error=>File.AppendAllText(Path.Combine(work,"engine-errors.log"),error+Environment.NewLine);
        foreach(var name in new[]{"two-pages.pdf","rotated-crop.pdf","embedded-font.pdf","scan.pdf","jpx.pdf","encrypted.pdf"}){
            Console.WriteLine("Corpus file: "+name);
            var source=await File.ReadAllBytesAsync(Path.Combine(fixtures,name));var doc=await Import(library,name,source);string? password=name=="encrypted.pdf"?"qa-reader":null;
            if(password!=null){var locked=await library.ReadAsync(doc.Id,doc.Preferred,0,800,null,Ct);Require(!locked.Success&&locked.Error!.Code=="password-required","Password prompt");var wrong=await library.ReadAsync(doc.Id,doc.Preferred,0,800,"wrong-qa-password",Ct);Require(!wrong.Success&&wrong.Error!.Code=="password-required","Wrong password retry");}
            var page=Ok(await library.ReadAsync(doc.Id,doc.Preferred,0,800,password,Ct));Require(page.Raster!=null&&page.Raster.Bgra.Any(b=>b<240),"Actual PDF corpus raster: "+name);
            if(name is "two-pages.pdf" or "rotated-crop.pdf" or "embedded-font.pdf" or "encrypted.pdf"){
                Require(page.Words.Count>0,"Text corpus: "+name);var counts=page.Words.Take(3).Select(w=>new{w.Text,w.X,w.Y,w.Width,w.Height,Dark=DarkPixels(page,w)}).ToArray();
                await File.WriteAllTextAsync(Path.Combine(work,name+".geometry.json"),JsonSerializer.Serialize(new{page.PageWidth,page.PageHeight,page.Rotation,page.Raster!.Width,page.Raster.Height,words=counts}));Require(counts.All(w=>w.Dark>0),"Word selection matches rendered glyphs: "+name);
                if(name=="embedded-font.pdf")Require(page.Words.Any(w=>w.Text.Contains("Кириллица")),"Embedded Cyrillic extraction");
            }
            if(name=="two-pages.pdf")Require(Ok(await library.ReadAsync(doc.Id,doc.Preferred,1,600,null,Ct)).Section==1,"Second page navigation");
            if(name=="scan.pdf")Require(page.Words.Count==0,"Scan must not invent OCR");
            if(name is "rotated-crop.pdf" or "encrypted.pdf"){
                var word=page.Words.First();var edited=Ok(await library.SavePdfAsync(new(Guid.NewGuid(),doc.Version),doc.Id,doc.Preferred,[new("highlight",0,null,"Corpus highlight Ёж",word.X,word.Y,word.Width,word.Height)],false,password,Ct));
                var reopened=Ok(await library.ReadAsync(edited.Id,edited.Preferred,0,800,password,Ct));Require(reopened.Comments.Any(c=>c.Contents=="Corpus highlight Ёж"),"Corpus annotation roundtrip");await File.WriteAllBytesAsync(Path.Combine(work,"saved-"+name),await Export(library,edited,edited.Preferred));
            }
            Require(Hash(source)==Hash(await File.ReadAllBytesAsync(Path.Combine(fixtures,name))),"Untouched corpus source");results.Add(new{name,doc.Id,doc.Preferred,page.Sections,page.Rotation,words=page.Words.Count});
        }
        var count=Ok(await library.ListAsync(Ct)).Count;
        using(var tooLarge=new OversizedPdfStream()){var rejected=await library.StageImportAsync("oversized.pdf",tooLarge,Ct);Require(!rejected.Success,"Oversized PDF rejected before parsing");}
        using(var input=File.OpenRead(Path.Combine(fixtures,"truncated.pdf"))){var rejected=await library.StageImportAsync("truncated.pdf",input,Ct);Require(!rejected.Success,"Malformed PDF rejected");}
        Require(Ok(await library.ListAsync(Ct)).Count==count,"Failed import leaves current catalog");
        var current=Ok(await library.ListAsync(Ct)).First();var pending=Path.Combine(work,"Documents",current.Id.ToString("N"),".pending");Directory.CreateDirectory(pending);await File.WriteAllTextAsync(Path.Combine(pending,Guid.NewGuid().ToString("N")+".json"),"{invalid");
        var stillReadable=Ok(await library.GetAsync(current.Id,Ct));Require(stillReadable.Availability?.Code=="recovery-pending","Damaged recovery journal is actionable, old metadata stays readable");Ok(await library.ReadAsync(current.Id,current.Preferred,0,600,null,Ct));
        return new{scenario="D06",variant="pdf-corpus",passed=true,results,malformedRejected=true,damagedJournalPreservesReadableVersion=true};
    }
    static byte[] EditEpub(Action<ZipArchive> change){using var data=new MemoryStream();data.Write(Epub());data.Position=0;using(var zip=new ZipArchive(data,ZipArchiveMode.Update,true))change(zip);return data.ToArray();}
    static void ZipText(ZipArchive zip,string name,string text){zip.GetEntry(name)?.Delete();using var writer=new StreamWriter(zip.CreateEntry(name).Open(),new UTF8Encoding(false));writer.Write(text);}
    static async Task<object> BookCorpus(string work){
        var fixtures=Path.Combine(Path.GetDirectoryName(work)!,"fixtures-v2");var seed=await File.ReadAllBytesAsync(Path.Combine(fixtures,"Книга-иллюстрация.fb2"));
        await using var profile=new SqliteProfile(Path.Combine(work,"profile"));await using var library=new DocumentLibrary(profile,Path.Combine(work,"Documents"));
        var original=await Import(library,"Original.fb2",seed);var saved=Hash(await Export(library,original,original.Preferred));
        var secretPath=Path.Combine(work,"outside-secret.txt");await File.WriteAllTextAsync(secretPath,"OWN_QA_SENTINEL_NOT_TO_LOAD");
        using var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();var url="http://127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port+"/must-not-load";
        var active=EditEpub(zip=>ZipText(zip,"EPUB/text/one.xhtml","<html><body><h1>Inert content</h1><p id='safe'>Native readable body <a href='javascript:alert(1)'>blocked link</a></p><img src='"+url+"' alt='No ambient image'/><script>RUN_FORBIDDEN</script><iframe src='"+url+"'/></body></html>"));
        var safe=await Import(library,"Inert.epub",active);var page=Ok(await library.ReadAsync(safe.Id,safe.Preferred,0,800,null,Ct));Require(page.Blocks.Any(b=>b.Text.Contains("Native readable body"))&&!page.Blocks.Any(b=>b.Text.Contains("RUN_FORBIDDEN")||b.Text.Contains("OWN_QA_SENTINEL_NOT_TO_LOAD"))&&page.Blocks.SelectMany(b=>b.Spans).All(s=>s.Target==null),"No active content or javascript targets");
        var oversizedImage=new byte[24];new byte[]{137,80,78,71,13,10,26,10}.CopyTo(oversizedImage,0);BinaryPrimitives.WriteInt32BigEndian(oversizedImage.AsSpan(16),40000);BinaryPrimitives.WriteInt32BigEndian(oversizedImage.AsSpan(20),40000);
        var cases=new Dictionary<string,byte[]>{
            ["path-escape.epub"]=EditEpub(zip=>ZipText(zip,"../escaped.txt","OWN_QA_ESCAPE")),
            ["zip-bomb.epub"]=EditEpub(zip=>ZipText(zip,"EPUB/text/one.xhtml",new string('A',2*1024*1024))),
            ["external-entity.fb2"]=Encoding.UTF8.GetBytes("<!DOCTYPE FictionBook [<!ENTITY secret SYSTEM '"+new Uri(secretPath).AbsoluteUri+"'>]><FictionBook><body><section><p>&secret;</p></section></body></FictionBook>"),
            ["malformed.fb2"]=Encoding.UTF8.GetBytes("<FictionBook><body>"),
            ["image-quota.fb2"]=Encoding.UTF8.GetBytes("<FictionBook xmlns:l='http://www.w3.org/1999/xlink'><body><section><p>Safe text</p><image l:href='#big'/></section></body><binary id='big' content-type='image/png'>"+Convert.ToBase64String(oversizedImage)+"</binary></FictionBook>")};
        int before=Ok(await library.ListAsync(Ct)).Count;var outcomes=new List<object>();
        foreach(var pair in cases){var hash=Hash(pair.Value);using var stream=new MemoryStream(pair.Value);var result=await library.StageImportAsync(pair.Key,stream,Ct);Require(!result.Success&&result.Error!.Code=="invalid-document","Actionable safe rejection: "+pair.Key);Require(Hash(pair.Value)==hash&&Ok(await library.ListAsync(Ct)).Count==before,"Failed source/catalog unchanged");outcomes.Add(new{file=pair.Key,result.Error!.Code});}
        Require(Hash(await Export(library,original,original.Preferred))==saved&&!File.Exists(Path.Combine(work,"escaped.txt")),"Original file and confinement retained");await Task.Delay(150);Require(!listener.Pending(),"No automatic network fetch");
        var obfuscated=EditEpub(zip=>{
            var entry=zip.GetEntry("EPUB/package.opf")!;string package;using(var reader=new StreamReader(entry.Open()))package=reader.ReadToEnd();ZipText(zip,"EPUB/package.opf",package.Replace("</manifest>","<item id='font' href='book.ttf' media-type='font/ttf'/></manifest>"));
            ZipText(zip,"EPUB/book.ttf","Ignored obfuscated font, native reader uses its own font");ZipText(zip,"META-INF/encryption.xml","<encryption xmlns='urn:oasis:names:tc:opendocument:xmlns:container' xmlns:enc='http://www.w3.org/2001/04/xmlenc#'><enc:EncryptedData><enc:EncryptionMethod Algorithm='http://www.idpf.org/2008/embedding'/><enc:CipherData><enc:CipherReference URI='EPUB/book.ttf'/></enc:CipherData></enc:EncryptedData></encryption>");
        });
        var fontBook=await Import(library,"Obfuscated-font.epub",obfuscated);Require(Ok(await library.ReadAsync(fontBook.Id,fontBook.Preferred,0,800,null,Ct)).Blocks.Count>0,"Readable EPUB text is not rejected for an ignored obfuscated font");
        return new{scenario="D06",variant="book-corpus",passed=true,original.Id,outcomes,noNetwork=true,noFileEscape=true,ignoredObfuscatedFont=true};
    }
    sealed class OversizedPdfStream : Stream {
        long position;public override bool CanRead=>true;public override bool CanSeek=>false;public override bool CanWrite=>false;
        public override long Length=>DocumentLibrary.MaxFileBytes+1;public override long Position{get=>position;set=>throw new NotSupportedException();}
        public override int Read(byte[] buffer,int offset,int count){int n=(int)Math.Min(count,Length-position);Array.Clear(buffer,offset,n);position+=n;return n;}
        public override void Flush(){}public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();public override void SetLength(long value)=>throw new NotSupportedException();public override void Write(byte[] buffer,int offset,int count)=>throw new NotSupportedException();
    }
}
