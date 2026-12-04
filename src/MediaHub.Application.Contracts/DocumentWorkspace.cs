namespace MediaHub.Application.Contracts;

// Optional service1.9. Only the host stages a user-selected stream; extensions
// receive opaque candidates/UUIDs and never filesystem or native PDF handles.
public sealed record DocumentCandidate(Guid Id,string Title,string Format,long Bytes,string Sha256,string Digest,IReadOnlyList<Fault> Blockers);
public sealed record DocumentRevision(Guid Id,string Sha256,long Bytes,IReadOnlyList<Guid> Parents,DateTimeOffset Created,bool Available);
public sealed record ReadingPosition(Guid Revision,int Section,string Anchor,int Offset,double Scale=1);
public sealed record ReadingBookmark(Guid Id,string Title,ReadingPosition Position);
public sealed record DocumentInfo(Guid Id,string Version,string Title,string Format,Guid Preferred,
    IReadOnlyList<DocumentRevision> Revisions,IReadOnlyList<Guid> Heads,int Sections,
    ReadingPosition? Position,IReadOnlyList<ReadingBookmark> Bookmarks,Fault? Availability=null);
public sealed record ReaderOutline(string Title,int Section,string Anchor="");
public sealed record ReaderSpan(string Text,bool Emphasis=false,bool Strong=false,string? Target=null,string? Color=null);
public sealed record ReaderBlock(string Id,string Kind,string Text,IReadOnlyList<ReaderSpan> Spans,string? Image=null,string? Target=null,string? Alignment=null,int ImageWidth=0,int ImageHeight=0);
public sealed record PdfWord(string Text,double X,double Y,double Width,double Height);
public sealed record PdfComment(string Id,int Page,string Kind,string Contents,double X,double Y,double Width,double Height);
public sealed record ReaderRaster(int Width,int Height,byte[] Bgra);
public sealed record ReaderPage(Guid Revision,string Format,int Section,int Sections,string Title,
    IReadOnlyList<ReaderOutline> Outline,IReadOnlyList<ReaderBlock> Blocks,
    ReaderRaster? Raster,IReadOnlyList<PdfWord> Words,IReadOnlyList<PdfComment> Comments,
    double PageWidth=0,double PageHeight=0,int Rotation=0);
public sealed record PdfMutation(string Kind,int Page,string? Id,string Contents,double X=0,double Y=0,double Width=0,double Height=0);
public sealed record ReaderSearchHit(int Section,string Anchor,int Offset,string Excerpt);
public interface IDocumentWorkspace {
    ValueTask<Result<IReadOnlyList<DocumentInfo>>> ListAsync(CancellationToken cancellation);
    ValueTask<Result<DocumentInfo>> GetAsync(Guid document,CancellationToken cancellation);
    ValueTask<Result<DocumentInfo>> ImportAsync(Guid candidate,string digest,CancellationToken cancellation);
    ValueTask<Result<ReaderPage>> ReadAsync(Guid document,Guid revision,int section,int pixelWidth,string? password,CancellationToken cancellation);
    ValueTask<Result<byte[]>> ImageAsync(Guid document,Guid revision,string image,CancellationToken cancellation);
    ValueTask<Result<IReadOnlyList<ReaderSearchHit>>> SearchAsync(Guid document,Guid revision,string text,string? password,CancellationToken cancellation);
    ValueTask<Result<DocumentInfo>> SavePdfAsync(Command command,Guid document,Guid revision,IReadOnlyList<PdfMutation> mutations,bool allowBranch,string? password,CancellationToken cancellation);
    ValueTask<Result<DocumentInfo>> PreferAsync(Guid document,string version,Guid revision,bool resolve,CancellationToken cancellation);
    ValueTask<Result<bool>> PositionAsync(Guid document,ReadingPosition position,CancellationToken cancellation);
    ValueTask<Result<DocumentInfo>> BookmarkAsync(Guid document,string version,ReadingBookmark bookmark,bool remove,CancellationToken cancellation);
    ValueTask<Result<bool>> ExportAsync(Guid document,Guid revision,Stream destination,CancellationToken cancellation);
}
