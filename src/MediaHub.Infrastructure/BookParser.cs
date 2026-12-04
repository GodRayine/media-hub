using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using MediaHub.Application.Contracts;

namespace MediaHub.Infrastructure;

internal sealed record ParsedBook(string Title,List<ReaderBlock[]> Sections,ReaderOutline[] Outline,Dictionary<string,byte[]> Images);

// Reflowable books become inert native blocks, never a browser document. Resource
// names stay archive-relative and case-sensitive on every host filesystem.
internal sealed class BookParser {
    const int XmlLimit=16*1024*1024;
    readonly List<ReaderBlock[]> sections=[];
    readonly List<ReaderOutline> outline=[];
    readonly Dictionary<string,byte[]> images=new(StringComparer.Ordinal);
    readonly Dictionary<string,string> imageNames=new(StringComparer.Ordinal);
    readonly Dictionary<string,(int Section,string Anchor)> anchors=new(StringComparer.Ordinal);
    readonly List<(string Path,XElement Body,Dictionary<string,string> Css)> sources=[];
    int blockCount;long imageBytes;
    static readonly HashSet<string> Omitted=new(["script","style","head","description","binary","iframe","object","embed","form","input","button","audio","video"],StringComparer.Ordinal);
    static readonly HashSet<string> Paragraphs=new(["p","h1","h2","h3","h4","h5","h6","subtitle","v","text-author","pre","li","td","th","figcaption"],StringComparer.Ordinal);
    static readonly Regex Entities=new(@"&([A-Za-z][A-Za-z0-9]+);",RegexOptions.CultureInvariant,TimeSpan.FromSeconds(1));
    static readonly Regex Space=new(@"\s+",RegexOptions.CultureInvariant,TimeSpan.FromSeconds(1));
    static readonly Regex CssRules=new(@"([^{}]+)\{([^{}]*)\}",RegexOptions.CultureInvariant,TimeSpan.FromSeconds(1));
    public static ParsedBook Parse(byte[] bytes,string format){
        var parser=new BookParser();string title=format switch{"epub"=>parser.Epub(bytes),"fb2"=>parser.Fb2(bytes),_=>throw new InvalidDataException("Book format")};
        if(parser.sources.Count is <1 or >2048)throw new InvalidDataException("Book section quota");
        for(int s=0;s<parser.sources.Count;s++)parser.BuildSection(s);
        if(parser.blockCount==0)throw new InvalidDataException("No readable book content");
        for(int s=0;s<parser.sections.Count;s++)parser.sections[s]=parser.sections[s].Select(b=>b with{Spans=b.Spans.Select(span=>span with{Target=parser.Target(span.Target)}).ToArray(),Target=parser.Target(b.Target)}).ToArray();
        return new(title,parser.sections,parser.outline.ToArray(),parser.images);
    }
    static XDocument Xml(byte[] data,bool xhtml=false){
        if(data.Length>XmlLimit)throw new InvalidDataException("XML quota");
        var settings=new XmlReaderSettings{DtdProcessing=xhtml?DtdProcessing.Ignore:DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=XmlLimit,MaxCharactersFromEntities=0,IgnoreComments=true};
        // EPUB XHTML commonly references the standard HTML entities. Replace only
        // named entities with numeric references; escaped markup remains text.
        string? text=null;
        if(xhtml){using var input=new StreamReader(new MemoryStream(data),Encoding.UTF8,true);text=Entities.Replace(input.ReadToEnd(),m=>{
            if(m.Groups[1].Value is "amp" or "lt" or "gt" or "apos" or "quot")return m.Value;
            var decoded=WebUtility.HtmlDecode(m.Value);return decoded==m.Value?m.Value:string.Concat(decoded.EnumerateRunes().Select(r=>"&#"+r.Value+";"));
        });}
        using(var reader=text==null?XmlReader.Create(new MemoryStream(data),settings):XmlReader.Create(new StringReader(text),settings))while(reader.Read())if(reader.Depth>64)throw new InvalidDataException("XML depth quota");
        using var parse=text==null?XmlReader.Create(new MemoryStream(data),settings):XmlReader.Create(new StringReader(text),settings);return XDocument.Load(parse,LoadOptions.PreserveWhitespace);
    }
    static string Name(XElement e)=>e.Name.LocalName.ToLowerInvariant();
    static string Attr(XElement e,string name)=>e.Attributes().FirstOrDefault(a=>a.Name.LocalName==name)?.Value??"";
    static string Plain(XElement? element)=>element==null?"":Space.Replace(element.Value," ").Trim();
    static string PathName(string from,string href){
        if(href.Length>4096||href.Contains('\\')||href.Contains('\0')||href.StartsWith('/')||href.StartsWith("//")||Uri.TryCreate(href,UriKind.Absolute,out _))throw new InvalidDataException("External archive resource");
        var parts=new List<string>();var slash=from.LastIndexOf('/');if(slash>=0)parts.AddRange(from[..slash].Split('/'));
        foreach(var part in Uri.UnescapeDataString(href).Split('/')){
            if(part is "" or ".")continue;if(part==".."){if(parts.Count==0)throw new InvalidDataException("Archive escape");parts.RemoveAt(parts.Count-1);}
            else{if(part.Any(char.IsControl)||part.Contains(':')||part.Contains('\\'))throw new InvalidDataException("Archive path");parts.Add(part);}
        }
        return string.Join('/',parts);
    }
    string Epub(byte[] bytes){
        using var zip=new ZipArchive(new MemoryStream(bytes),ZipArchiveMode.Read);
        if(zip.Entries.Count>4096)throw new InvalidDataException("EPUB entry quota");
        var entries=new Dictionary<string,ZipArchiveEntry>(StringComparer.Ordinal);long expanded=0;
        foreach(var entry in zip.Entries){
            if(entry.FullName.EndsWith('/'))continue;
            var key=PathName("",entry.FullName);if(key!=entry.FullName||!entries.TryAdd(key,entry))throw new InvalidDataException("EPUB ambiguous entry");
            expanded=checked(expanded+entry.Length);if(expanded>128L*1024*1024||entry.Length>32L*1024*1024||entry.Length>Math.Max(1024*1024,entry.CompressedLength*100))throw new InvalidDataException("EPUB expansion quota");
        }
        byte[] Read(string path,int limit=XmlLimit){
            if(!entries.TryGetValue(path,out var entry)||entry.Length>limit)throw new InvalidDataException("Missing/oversized EPUB resource");
            using var stream=entry.Open();using var output=new MemoryStream();var buffer=new byte[32768];int count;while((count=stream.Read(buffer))>0){if(output.Length+count>limit)throw new InvalidDataException("Resource quota");output.Write(buffer,0,count);}return output.ToArray();
        }
        if(Encoding.ASCII.GetString(Read("mimetype",64)).Trim()!="application/epub+zip")throw new InvalidDataException("EPUB mimetype");
        var container=Xml(Read("META-INF/container.xml"));var packagePath=PathName("",container.Descendants().FirstOrDefault(e=>Name(e)=="rootfile")?.Attribute("full-path")?.Value??throw new InvalidDataException("EPUB rootfile"));
        var package=Xml(Read(packagePath));var manifest=package.Descendants().FirstOrDefault(e=>Name(e)=="manifest")??throw new InvalidDataException("EPUB manifest");
        var items=manifest.Elements().Where(e=>Name(e)=="item").ToDictionary(e=>Attr(e,"id"),e=>e,StringComparer.Ordinal);
        if(entries.ContainsKey("META-INF/encryption.xml")){
            var encryption=Xml(Read("META-INF/encryption.xml"));
            foreach(var encrypted in encryption.Descendants().Where(e=>Name(e)=="encrypteddata")){
                var method=encrypted.Descendants().FirstOrDefault(e=>Name(e)=="encryptionmethod");var reference=encrypted.Descendants().FirstOrDefault(e=>Name(e)=="cipherreference");
                if(method==null||reference==null||Attr(method,"Algorithm")!="http://www.idpf.org/2008/embedding")throw new InvalidDataException("Encrypted EPUB resources unsupported");
                var resource=PathName("",Attr(reference,"URI"));var item=items.Values.SingleOrDefault(e=>PathName(packagePath,Attr(e,"href"))==resource);
                if(item==null||Attr(item,"media-type") is not ("font/ttf" or "font/otf" or "font/woff" or "font/woff2" or "application/vnd.ms-opentype" or "application/font-sfnt"))throw new InvalidDataException("Encrypted EPUB content unsupported");
                // Native text uses the user's reading font. The obfuscated font is
                // deliberately unused; no protected content is decrypted or fetched.
            }
        }
        foreach(var item in items.Values.Where(e=>Attr(e,"media-type").StartsWith("image/",StringComparison.Ordinal))){var path=PathName(packagePath,Attr(item,"href"));if(entries.ContainsKey(path))AddImage(path,Read(path,16*1024*1024));}
        var cssFiles=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var item in items.Values.Where(e=>Attr(e,"media-type")=="text/css")){
            var path=PathName(packagePath,Attr(item,"href"));if(entries.ContainsKey(path))cssFiles.Add(path,Encoding.UTF8.GetString(Read(path,1024*1024)));
        }
        var spine=package.Descendants().FirstOrDefault(e=>Name(e)=="spine")??throw new InvalidDataException("EPUB spine");
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var reference in spine.Elements().Where(e=>Name(e)=="itemref")){
            if(!items.TryGetValue(Attr(reference,"idref"),out var item)||Attr(item,"media-type") is not ("application/xhtml+xml" or "text/html"))throw new InvalidDataException("Unsupported EPUB spine resource");
            var path=PathName(packagePath,Attr(item,"href"));if(!seen.Add(path))continue;
            var document=Xml(Read(path),true);var body=document.Descendants().FirstOrDefault(e=>Name(e)=="body")??throw new InvalidDataException("EPUB body");
            var localCss=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(var link in document.Descendants().Where(e=>Name(e)=="link"&&Attr(e,"rel").Split(' ').Contains("stylesheet"))){
                try{if(cssFiles.TryGetValue(PathName(path,Attr(link,"href")),out var stylesheet))CollectCss(stylesheet,localCss);}catch(InvalidDataException){/* No external resources. */}
            }
            foreach(var style in document.Descendants().Where(e=>Name(e)=="style"))CollectCss(style.Value,localCss);
            sources.Add((path,body,localCss));
        }
        return Plain(package.Descendants().FirstOrDefault(e=>Name(e)=="title"));
    }
    string Fb2(byte[] bytes){
        var document=Xml(bytes);if(document.Root==null||Name(document.Root)!="fictionbook")throw new InvalidDataException("FB2 root");
        foreach(var binary in document.Root.Elements().Where(e=>Name(e)=="binary")){
            if(binary.Value.Length>24*1024*1024)throw new InvalidDataException("FB2 binary quota");
            if(Attr(binary,"content-type") is "image/png" or "image/jpeg" or "image/gif")AddImage("#"+Attr(binary,"id"),Convert.FromBase64String(binary.Value));
        }
        foreach(var body in document.Root.Elements().Where(e=>Name(e)=="body")){
            var children=body.Elements().Where(e=>Name(e)=="section").ToArray();if(children.Length==0)sources.Add(("fb2",body,new(StringComparer.Ordinal)));
            else foreach(var section in children)sources.Add(("fb2",section,new(StringComparer.Ordinal)));
        }
        return Plain(document.Descendants().FirstOrDefault(e=>Name(e)=="book-title"));
    }
    static void CollectCss(string text,Dictionary<string,string> css){
        foreach(Match match in CssRules.Matches(text)){
            foreach(var selector in match.Groups[1].Value.Split(',')){
                var key=selector.Trim();if(key.Length is 0 or >128||key.Any(c=>!(char.IsLetterOrDigit(c)||c is '.' or '#' or '-' or '_')))continue;
                if(css.Count>=2048&&!css.ContainsKey(key))throw new InvalidDataException("CSS rule quota");css[key]=css.GetValueOrDefault(key,"")+";"+match.Groups[2].Value;
            }
        }
    }
    static Dictionary<string,string> Style(XElement element,Dictionary<string,string> css){
        var text=css.GetValueOrDefault(Name(element),"");foreach(var cls in Attr(element,"class").Split(' ',StringSplitOptions.RemoveEmptyEntries))text+=";"+css.GetValueOrDefault("."+cls,"");text+=";"+css.GetValueOrDefault("#"+Attr(element,"id"),"")+";"+Attr(element,"style");
        var result=new Dictionary<string,string>(StringComparer.Ordinal);foreach(var declaration in text.Split(';')){int colon=declaration.IndexOf(':');if(colon>0)result[declaration[..colon].Trim().ToLowerInvariant()]=declaration[(colon+1)..].Trim().ToLowerInvariant();}return result;
    }
    void AddImage(string path,byte[] bytes){
        if(imageNames.ContainsKey(path))throw new InvalidDataException("Duplicate book image");
        if(!ImageDimensions(bytes,out int w,out int h))return;
        if(w<=0||h<=0||(long)w*h>16000000||bytes.Length>16*1024*1024||(imageBytes+=bytes.Length)>32*1024*1024)throw new InvalidDataException("Book image quota");
        var id=Convert.ToHexString(SHA256.HashData(bytes));images.TryAdd(id,bytes);imageNames.Add(path,id);
    }
    internal static bool ImageDimensions(ReadOnlySpan<byte> b,out int w,out int h){
        w=h=0;if(b.Length>=24&&b[..8].SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})){w=BinaryPrimitives.ReadInt32BigEndian(b[16..]);h=BinaryPrimitives.ReadInt32BigEndian(b[20..]);return true;}
        if(b.Length>=10&&(b[..6].SequenceEqual("GIF87a"u8)||b[..6].SequenceEqual("GIF89a"u8))){w=BinaryPrimitives.ReadUInt16LittleEndian(b[6..]);h=BinaryPrimitives.ReadUInt16LittleEndian(b[8..]);return true;}
        if(b.Length<4||b[0]!=255||b[1]!=216)return false;
        int p=2;while(p+4<=b.Length){if(b[p++]!=255)return false;while(p<b.Length&&b[p]==255)p++;if(p>=b.Length)return false;int marker=b[p++];if(marker is 0xD9 or 0xDA)return false;if(marker is 0x01 or >=0xD0 and <=0xD7)continue;int length=BinaryPrimitives.ReadUInt16BigEndian(b[p..]);if(length<2||p+length>b.Length)return false;
            if(marker is >=0xC0 and <=0xCF && marker is not (0xC4 or 0xC8 or 0xCC)){if(length<7)return false;h=BinaryPrimitives.ReadUInt16BigEndian(b[(p+3)..]);w=BinaryPrimitives.ReadUInt16BigEndian(b[(p+5)..]);return true;}p+=length;
        }return false;
    }
    string Link(string path,string href){
        if(href.Length>2048)return "";
        if((href.StartsWith("https://",StringComparison.OrdinalIgnoreCase)||href.StartsWith("http://",StringComparison.OrdinalIgnoreCase))&&WebAddress.TryNormalize(href,out var web))return "external:"+web;
        if(Uri.TryCreate(href,UriKind.Absolute,out _))return "";
        int hash=href.IndexOf('#');var file=hash<0?href:href[..hash];var fragment=hash<0?"":Uri.UnescapeDataString(href[(hash+1)..]);
        try{return (path=="fb2"?"fb2":file.Length==0?path:PathName(path,file))+"#"+fragment;}catch(InvalidDataException){return "";}
    }
    string? Target(string? key){
        if(string.IsNullOrEmpty(key))return null;if(key.StartsWith("external:",StringComparison.Ordinal))return key;
        return anchors.TryGetValue(key,out var found)?"s:"+found.Section+":"+Uri.EscapeDataString(found.Anchor):null;
    }
    void BuildSection(int index){
        var source=sources[index];var blocks=new List<ReaderBlock>();anchors.TryAdd(source.Path+"#",(index,""));
        string Id(XElement e){var id=Attr(e,"id");return source.Path+"#"+(id.Length>0?id:"section-"+index+"-block-"+blocks.Count);}
        void Register(XElement e,string block){var id=Attr(e,"id");if(id.Length>0){if(id.Length>512)throw new InvalidDataException("Book anchor quota");anchors.TryAdd(source.Path+"#"+id,(index,block));}}
        void Add(ReaderBlock block){if(++blockCount>100000||block.Text.Length>2000000)throw new InvalidDataException("Book text quota");blocks.Add(block);}
        List<ReaderSpan> Spans(XElement root){
            var result=new List<ReaderSpan>();
            void Visit(XNode node,bool em,bool strong,string? target,string? color){
                if(node is XText text){var value=root.Name.LocalName=="pre"?text.Value:Space.Replace(text.Value," ");if(value.Length>0)result.Add(new(value,em,strong,target,color));return;}
                if(node is not XElement e||Omitted.Contains(Name(e)))return;
                var name=Name(e);if(name is "img" or "image")return;if(name=="br"){result.Add(new("\n",em,strong,target,color));return;}
                var style=Style(e,source.Css);em|=name is "em" or "emphasis" or "i"||style.GetValueOrDefault("font-style")=="italic";strong|=name is "strong" or "b" or "th"||style.GetValueOrDefault("font-weight") is "bold" or "600" or "700" or "800" or "900";
                var candidate=style.GetValueOrDefault("color");if(candidate!=null&&Regex.IsMatch(candidate,@"^#[0-9a-f]{6}$",RegexOptions.CultureInvariant,TimeSpan.FromSeconds(1)))color=candidate;
                if(name=="a")target=Link(source.Path,Attr(e,"href"));Register(e,Id(root));foreach(var child in e.Nodes())Visit(child,em,strong,target,color);
            }
            Visit(root,false,false,null,null);return result;
        }
        void Image(XElement e){
            var raw=Attr(e,Name(e)=="img"?"src":"href");string key;
            try{key=source.Path=="fb2"?raw:PathName(source.Path,raw);}catch(InvalidDataException){key="";}
            var id=Id(e);Register(e,id);var image=imageNames.GetValueOrDefault(key);int w=0,h=0;if(image!=null)ImageDimensions(images[image],out w,out h);Add(new(id,"image",Attr(e,"alt"),[],image,ImageWidth:w,ImageHeight:h));
        }
        void Walk(XElement element){
            var name=Name(element);if(Omitted.Contains(name))return;
            if(name is "img" or "image"){Image(element);return;}
            bool title=name=="title";if(Paragraphs.Contains(name)||title){
                var id=Id(element);Register(element,id);var spans=Spans(element);var text=string.Concat(spans.Select(s=>s.Text));
                string kind=title||name is "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "subtitle"?"heading":name=="li"?"list":name is "pre" or "code"?"code":name=="v"?"verse":"paragraph";
                if(!string.IsNullOrWhiteSpace(text)){
                    var alignment=Style(element,source.Css).GetValueOrDefault("text-align");if(alignment is not ("left" or "right" or "center" or "justify"))alignment=null;
                    Add(new(id,kind,text,spans,Alignment:alignment));if(kind=="heading")outline.Add(new(text.Trim(),index,id));
                }
                foreach(var image in element.Descendants().Where(e=>Name(e) is "img" or "image"))Image(image);return;
            }
            int first=blocks.Count;
            foreach(var node in element.Nodes()){
                if(node is XElement child)Walk(child);
                else if(node is XText t&&!string.IsNullOrWhiteSpace(t.Value)){var text=Space.Replace(t.Value," ");Add(new(source.Path+"#section-"+index+"-block-"+blocks.Count,"paragraph",text,[new(text)]));}
            }
            if(blocks.Count>first)Register(element,blocks[first].Id);
        }
        Walk(source.Body);sections.Add(blocks.ToArray());if(!outline.Any(o=>o.Section==index))outline.Add(new("Раздел "+(index+1),index,blocks.FirstOrDefault()?.Id??""));
    }
}
