using System.Security.Cryptography;
using System.Text.Json;
using KillerPdf.Engine.Documents;
using KillerPdf.Engine.Editing;
using KillerPdf.Engine.Rendering;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure.Downloads;
namespace MediaHub.Infrastructure;

public sealed partial class DocumentLibrary {
    sealed class DocumentPasswordException : Exception;
    sealed record Recovery(Guid Document,Revision Revision);
    readonly Dictionary<Guid,ParsedBook> books=[];
    static PdfDocument OpenPdf(byte[] bytes,string? password){
        PdfDocument pdf;
        try{pdf=password==null?PdfDocument.Open(bytes):PdfDocument.Open(bytes,password);}
        catch(OverflowException)when(password!=null){
            // Some writers serialize the 32 permission bits as an unsigned PDF
            // integer. The engine's bounded compatibility reader handles this;
            // authentication and the encrypted source bytes are still required.
            if(!PdfDocument.Open(bytes).IsEncrypted)throw;pdf=PdfDocument.OpenWithCompatibilityRecovery(bytes,password);
        }
        if(!pdf.CanReadPageContent)throw new DocumentPasswordException();return pdf;
    }
    static async Task<(string Title,int Sections)> Inspect(string path,string format,CancellationToken ct){
        var bytes=await File.ReadAllBytesAsync(path,ct);
        if(format!="pdf"){var book=BookParser.Parse(bytes,format);return (book.Title,book.Sections.Count);}
        var pdf=PdfDocument.Open(bytes);if(!pdf.CanReadPageContent)return ("",0);
        var count=new PdfPageContentReader(pdf).PageCount;if(count is <1 or >12000)throw new InvalidDataException("PDF page quota");return ("",count);
    }
    async Task<ParsedBook> Book(Item item,Guid revision,CancellationToken ct){
        // A cache entry contains only a previously hash-verified immutable snapshot.
        // Reusing its own parsed bytes does not trust a subsequently modified file.
        if(books.TryGetValue(revision,out var cached))return cached;var bytes=await Bytes(item,revision,ct);
        var book=BookParser.Parse(bytes,item.Format);if(books.Count>=2)books.Clear();books.Add(revision,book);return book;
    }
    public ValueTask<Result<ReaderPage>> ReadAsync(Guid id,Guid revision,int section,int pixelWidth,string? password,CancellationToken ct)=>Run<ReaderPage>(async token=>{
        var item=Find(id);
        if(item.Format!="pdf"){
            var book=await Book(item,revision,token);if(section<0||section>=book.Sections.Count)throw new ArgumentOutOfRangeException(nameof(section));
            return Result<ReaderPage>.Ok(new(revision,item.Format,section,book.Sections.Count,item.Title,book.Outline,book.Sections[section],null,[],[]));
        }
        var bytes=await Bytes(item,revision,token);var pdf=OpenPdf(bytes,password);var content=new PdfPageContentReader(pdf);int count=content.PageCount;
        if(count is <1 or >12000||section<0||section>=count)throw new ArgumentOutOfRangeException(nameof(section));
        var geometries=PdfPageInformation.Read(pdf);var geometry=geometries[section];if(geometry.Width<=0||geometry.Height<=0||!double.IsFinite(geometry.Width+geometry.Height)||geometry.Width+geometry.Height>100000)throw new InvalidDataException("PDF geometry quota");
        int rotation=((geometry.Rotation%360)+360)%360;if(rotation is not (0 or 90 or 180 or 270))throw new InvalidDataException("Unsupported page rotation");
        var text=content.Read(section,token);var width=Math.Clamp(pixelWidth,256,1800);var ratio=rotation is 90 or 270?geometry.Width/geometry.Height:geometry.Height/geometry.Width;
        var height=Math.Max(1,(int)Math.Round(width*ratio));if((long)width*height>4000000){var factor=Math.Sqrt(4000000d/(width*(double)height));width=Math.Max(1,(int)(width*factor));height=Math.Max(1,(int)(height*factor));}
        ReaderRaster raster;
        if(PdfRasterizer!=null)raster=await PdfRasterizer(PathFor(item,item.Revisions.Single(r=>r.Id==revision)),section,width,height,password,token);
        else{var rendered=new PdfPageRenderer(pdf).Render(section,new PdfRenderOptions(width,height,false,true,true,16000000){CacheResult=false,MaximumParallelism=2},token);raster=new(rendered.Width,rendered.Height,rendered.Pixels.ToArray());}
        if(raster.Width<=0||raster.Height<=0||(long)raster.Width*raster.Height>4000000||raster.Bgra.Length!=(long)raster.Width*raster.Height*4)throw new InvalidDataException("Raster quota");
        var words=text.Words.Take(100000).Select(w=>{
            var b=w.BoundingBox;var r=Rotate(b.Left/text.Width,1-b.Top/text.Height,b.Width/text.Width,b.Height/text.Height,rotation);return new PdfWord(w.Text,r.X,r.Y,r.W,r.H);
        }).ToArray();
        var comments=PdfCommentReader.Read(pdf,false,[section]).Select(c=>{
            var b=c.Bounds;var r=b is {} box?Rotate((box.Left-geometry.Left)/geometry.Width,1-(box.Top-geometry.Bottom)/geometry.Height,box.Width/geometry.Width,box.Height/geometry.Height,rotation):(0d,0d,0d,0d);
            return new PdfComment(CommentId(c),c.PageIndex,c.Subtype,c.Contents??"",r.Item1,r.Item2,r.Item3,r.Item4);
        }).ToArray();
        if(item.Sections!=count){item=item with{Sections=count};await Replace(item,token);}
        return Result<ReaderPage>.Ok(new(revision,"pdf",section,count,item.Title,Enumerable.Range(0,count).Select(n=>new ReaderOutline("Страница "+(n+1),n)).ToArray(),[],raster,words,comments,geometry.Width,geometry.Height,rotation));
    },ct);
    static string CommentId(PdfCommentInfo comment)=>string.IsNullOrEmpty(comment.Name)?"index:"+comment.PageIndex+":"+comment.AnnotationIndex:comment.Name;
    internal static (double X,double Y,double W,double H) Rotate(double x,double y,double w,double h,int rotation)=>rotation switch{90=>(1-y-h,x,h,w),180=>(1-x-w,1-y-h,w,h),270=>(y,1-x-w,h,w),_=>(x,y,w,h)};
    static (double X,double Y,double W,double H) Unrotate(PdfMutation m,int rotation)=>Rotate(m.X,m.Y,m.Width,m.Height,(360-rotation)%360);
    public ValueTask<Result<byte[]>> ImageAsync(Guid id,Guid revision,string image,CancellationToken ct)=>Run<byte[]>(async token=>{
        var item=Find(id);if(item.Format=="pdf")throw new InvalidDataException();var book=await Book(item,revision,token);return book.Images.TryGetValue(image,out var bytes)?Result<byte[]>.Ok(bytes.ToArray()):Result<byte[]>.Fail("not-found","Иллюстрация недоступна.");
    },ct);
    public ValueTask<Result<IReadOnlyList<ReaderSearchHit>>> SearchAsync(Guid id,Guid revision,string query,string? password,CancellationToken ct)=>Run<IReadOnlyList<ReaderSearchHit>>(async token=>{
        query=query.Trim();if(query.Length is <1 or >256)return Result<IReadOnlyList<ReaderSearchHit>>.Fail("invalid-input","Введите от1до256 символов поиска.");
        var item=Find(id);var hits=new List<ReaderSearchHit>();
        void Scan(string text,int section,string anchor){int position=0;while(hits.Count<100&&(position=text.IndexOf(query,position,StringComparison.CurrentCultureIgnoreCase))>=0){int start=Math.Max(0,position-40),length=Math.Min(text.Length-start,query.Length+100);hits.Add(new(section,anchor,position,text.Substring(start,length)));position+=Math.Max(1,query.Length);}}
        using var budget=CancellationTokenSource.CreateLinkedTokenSource(token);budget.CancelAfter(TimeSpan.FromSeconds(30));
        if(item.Format=="pdf"){
            var reader=new PdfPageContentReader(OpenPdf(await Bytes(item,revision,token),password));for(int page=0;page<reader.PageCount&&hits.Count<100;page++){budget.Token.ThrowIfCancellationRequested();Scan(reader.Read(page,budget.Token).Text,page,"");}
        }else{var book=await Book(item,revision,token);for(int section=0;section<book.Sections.Count&&hits.Count<100;section++)foreach(var block in book.Sections[section]){budget.Token.ThrowIfCancellationRequested();Scan(block.Text,section,block.Id);}}
        return Result<IReadOnlyList<ReaderSearchHit>>.Ok(hits);
    },ct);
    public ValueTask<Result<DocumentInfo>> SavePdfAsync(Command command,Guid id,Guid basis,IReadOnlyList<PdfMutation> mutations,bool allowBranch,string? password,CancellationToken ct)=>Run<DocumentInfo>(async token=>{
        var item=Find(id);if(item.Format!="pdf")return Result<DocumentInfo>.Fail("unsupported-format","Аннотации доступны для PDF.");
        if(!allowBranch&&(item.Serial.ToString()!=command.ExpectedVersion||!item.Heads.Contains(basis)))return Result<DocumentInfo>.Fail("conflict","Документ изменился. Обновите его или сохраните правки отдельной версией.",false,"revision");
        if(mutations.Count is <1 or >256)throw new ArgumentException("Annotation batch quota");
        var original=await Bytes(item,basis,token);var pdf=OpenPdf(original,password);var geometries=PdfPageInformation.Read(pdf);var comments=PdfCommentReader.Read(pdf).ToArray();var editor=new PdfIncrementalAnnotationEditor(pdf);
        foreach(var m in mutations){
            token.ThrowIfCancellationRequested();if(m.Page<0||m.Page>=geometries.Count||m.Contents.Length>16000||m.Kind is not ("note" or "highlight" or "edit" or "delete"))throw new ArgumentException("Annotation data");
            if(m.Kind is "edit" or "delete"){
                var existing=comments.SingleOrDefault(c=>c.PageIndex==m.Page&&CommentId(c)==m.Id)??throw new InvalidDataException("Annotation changed");
                if(m.Kind=="edit")editor.SetAnnotationContentsAt(m.Page,existing.AnnotationIndex,m.Contents);else editor.RemoveAnnotationAt(m.Page,existing.AnnotationIndex);continue;
            }
            if(!new[]{m.X,m.Y,m.Width,m.Height}.All(double.IsFinite)||m.X<0||m.Y<0||m.Width<0||m.Height<0||m.X+m.Width>1.00001||m.Y+m.Height>1.00001||m.Kind=="highlight"&&(m.Width<=0||m.Height<=0))throw new ArgumentException("Annotation bounds");
            var g=geometries[m.Page];var box=Unrotate(m,((g.Rotation%360)+360)%360);var name="mh-"+Guid.NewGuid().ToString("N");
            double x=g.Left+box.X*g.Width,y=g.Bottom+(1-box.Y-box.H)*g.Height;
            if(m.Kind=="note")editor.AddTextNote(m.Page,x,Math.Clamp(y,g.Bottom+20,g.Bottom+g.Height),m.Contents,name:name);
            else editor.AddHighlight(m.Page,x,y,box.W*g.Width,box.H*g.Height,m.Contents,name:name);
        }
        var changed=editor.Build();if(changed.Length>MaxFileBytes||!changed.AsSpan(0,original.Length).SequenceEqual(original))throw new InvalidDataException("Incremental save did not preserve original");
        _=OpenPdf(changed,password);var rev=new Revision(Guid.NewGuid(),Convert.ToHexString(SHA256.HashData(changed)),changed.Length,[basis],DateTimeOffset.UtcNow);
        await CommitRevisionFile(item,rev,changed,token);var next=item with{Serial=item.Serial+1,Preferred=rev.Id,Revisions=[..item.Revisions,rev],Heads=[..item.Heads.Except([basis]),rev.Id]};
        await Replace(next,token);File.Delete(RecoveryPath(item,rev));return Result<DocumentInfo>.Ok(Public(next));
    },ct);
    public ValueTask<Result<DocumentInfo>> PreferAsync(Guid id,string version,Guid revision,bool resolve,CancellationToken ct)=>Run<DocumentInfo>(async token=>{
        var item=Find(id);if(item.Serial.ToString()!=version)return Result<DocumentInfo>.Fail("conflict","Список версий изменился. Обновите документ.");
        var selected=item.Revisions.SingleOrDefault(r=>r.Id==revision)??throw new FileNotFoundException();await VerifyFile(PathFor(item,selected),selected,token);
        Item next;
        if(resolve&&item.Heads.Length>1){
            var bytes=await Bytes(item,revision,token);var merge=new Revision(Guid.NewGuid(),selected.Hash,selected.Bytes,item.Heads,DateTimeOffset.UtcNow);await CommitRevisionFile(item,merge,bytes,token);
            next=item with{Serial=item.Serial+1,Preferred=merge.Id,Revisions=[..item.Revisions,merge],Heads=[merge.Id]};await Replace(next,token);File.Delete(RecoveryPath(item,merge));
        }else{next=item with{Serial=item.Serial+1,Preferred=revision};await Replace(next,token);}
        return Result<DocumentInfo>.Ok(Public(next));
    },ct);
    string RecoveryPath(Item item,Revision r)=>DownloadPaths.Safe(RootPath,item.Id.ToString("N")+"/.pending/"+r.Id.ToString("N")+".json");
    async Task CommitRevisionFile(Item item,Revision r,byte[] bytes,CancellationToken ct){
        var final=PathFor(item,r);Directory.CreateDirectory(Path.GetDirectoryName(final)!);var complete=final+".complete";
        await using(var file=new FileStream(final+".writing",FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,FileOptions.Asynchronous)){await file.WriteAsync(bytes,ct);await file.FlushAsync(ct);file.Flush(true);}File.Move(final+".writing",complete);
        var journal=RecoveryPath(item,r);Directory.CreateDirectory(Path.GetDirectoryName(journal)!);await using(var file=new FileStream(journal+".tmp",FileMode.CreateNew,FileAccess.Write,FileShare.None)){await JsonSerializer.SerializeAsync(file,new Recovery(item.Id,r),cancellationToken:ct);await file.FlushAsync(ct);file.Flush(true);}File.Move(journal+".tmp",journal);File.Move(complete,final);
    }
    async Task Recover(CancellationToken ct){
        recoveryFaults.Clear();
        void Warning(Guid id)=>recoveryFaults[id]=new("recovery-pending","Не удалось завершить восстановление рабочей копии. Предыдущие версии доступны; сохраните их копию через «Экспорт» и повторите восстановление после проверки хранилища.",true);
        static bool Recoverable(Exception e)=>e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or ArgumentException or FormatException or OverflowException or Microsoft.Data.Sqlite.SqliteException;
        foreach(var original in state.Items){
          try{
            var directory=DownloadPaths.Safe(RootPath,original.Id.ToString("N")+"/.pending");if(!Directory.Exists(directory))continue;
            int inspected=0;foreach(var path in Directory.EnumerateFiles(directory,"*.json").Take(65)){
              if(++inspected>64){Warning(original.Id);break;}
              try{
                ct.ThrowIfCancellationRequested();DownloadPaths.CheckLinks(path);if(new System.IO.FileInfo(path).Length>16384)throw new InvalidDataException("Recovery quota");
                var recovery=JsonSerializer.Deserialize<Recovery>(await File.ReadAllTextAsync(path,ct));if(recovery?.Revision is not {} rev||recovery.Document!=original.Id||Path.GetFileNameWithoutExtension(path)!=rev.Id.ToString("N"))throw new InvalidDataException("Recovery identity");
                var item=Find(original.Id);
                if(rev.Id==Guid.Empty||rev.Hash is not {Length:64}||!rev.Hash.All(Uri.IsHexDigit)||rev.Bytes is <=0 or >MaxFileBytes||rev.Parents==null||rev.Parents.Length is <1 or >16||rev.Parents.Distinct().Count()!=rev.Parents.Length||rev.Parents.Any(p=>p==rev.Id||!item.Revisions.Any(r=>r.Id==p)))throw new InvalidDataException("Recovery revision");
                if(item.Revisions.SingleOrDefault(r=>r.Id==rev.Id) is {} known){if(known.Hash!=rev.Hash||known.Bytes!=rev.Bytes||known.Created!=rev.Created||!known.Parents.SequenceEqual(rev.Parents))throw new InvalidDataException("Recovery revision collision");File.Delete(path);continue;}
                var final=PathFor(item,rev);if(!File.Exists(final)&&File.Exists(final+".complete")){await VerifyFile(final+".complete",rev,ct);File.Move(final+".complete",final);}
                if(!File.Exists(final))throw new FileNotFoundException();await VerifyFile(final,rev,ct);
                await Replace(item with{Serial=item.Serial+1,Preferred=rev.Id,Revisions=[..item.Revisions,rev],Heads=[..item.Heads.Except(rev.Parents),rev.Id]},ct);File.Delete(path);
              }catch(Exception e)when(Recoverable(e)){Warning(original.Id);}
            }
          }catch(Exception e)when(Recoverable(e)){Warning(original.Id);}
        }
    }
}
