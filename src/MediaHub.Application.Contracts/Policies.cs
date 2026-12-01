using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MediaHub.Application.Contracts;

public readonly record struct Actor(Guid Device,Guid Epoch,string Dataset);
public sealed record Operation(Actor Actor,long Counter,string PayloadHash);
public static class SyncPolicy {
    public const int PageLimit=256,PageBytes=1024*1024;
    public const long JournalWarningBytes=256L*1024*1024,JournalDefaultQuotaBytes=2L*1024*1024*1024;
    public static long ParseCounter(string value)=>long.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out var n)&&n>0&&n.ToString(CultureInfo.InvariantCulture)==value?n:throw new FormatException("Canonical positive int64 string required");
    // A frontier is a durable contiguous prefix, never max(received counter).
    public static long Advance(long current,IReadOnlySet<long> durable){while(current<long.MaxValue&&durable.Contains(current+1))current++;return current;}
    public static bool MayCompactPayload(DateTimeOffset created,DateTimeOffset now,long counter,IEnumerable<long> nonRevokedPeerAcks)=>now-created>=TimeSpan.FromDays(90)&&nonRevokedPeerAcks.All(ack=>ack>=counter);
    // Identity/hash/causal skeleton and deletion markers are retained in v1.
    public static bool MayDeleteTombstone=>false;
}
public sealed class CommandLedger {
    readonly Dictionary<Guid,(string Hash,string Receipt)> entries=[];
    public string Execute(Guid id,ReadOnlySpan<byte> canonicalPayload,Func<string> commit) {
        var hash=Convert.ToHexString(SHA256.HashData(canonicalPayload));
        if(entries.TryGetValue(id,out var previous))return previous.Hash==hash?previous.Receipt:throw new InvalidOperationException("command-id-reused");
        var receipt=commit();entries.Add(id,(hash,receipt));return receipt;
    }
}
public static class PairingPolicy {
    public const int SecretBytes=32;
    public static bool Accept(ReadOnlySpan<byte> expected,ReadOnlySpan<byte> supplied,DateTimeOffset expires,DateTimeOffset now,bool consumed,bool clientKeyProven,bool serverPinVerified)=>
        expected.Length==SecretBytes&&supplied.Length==SecretBytes&&!consumed&&now<expires&&clientKeyProven&&serverPinVerified&&CryptographicOperations.FixedTimeEquals(expected,supplied);
}

// Portable UI 1.0, a separate inert wire format, not trusted ViewNode delegates.
public static class PortableView {
    static readonly HashSet<string> Kinds=["column","row","grid","text","image","button","input","select","check","progress","frame","rule"];
    static readonly HashSet<string> Fields=["kind","id","text","role","value","style","enabled","columns","number","options","children","event"];
    static readonly HashSet<string> LegacyRoles=["body","h1","h2","small","muted","reading","error","status"];
    static readonly HashSet<string> Roles=[..LegacyRoles,"page","section","display","title","supporting","caption","label","control","input","metric","brand"];
    static readonly HashSet<string> Styles=["","primary","secondary","flat","active"];
    public static void Validate(ReadOnlySpan<byte> utf8) {
        if(utf8.Length>256*1024)throw new InvalidDataException("view-too-large");
        using var doc=JsonDocument.Parse(utf8.ToArray(),new JsonDocumentOptions{MaxDepth=40});
        var root=doc.RootElement;
        if(root.ValueKind!=JsonValueKind.Object||root.EnumerateObject().Select(p=>p.Name).Order().SequenceEqual(new[]{"apiMajor","apiMinor","root"}.Order())==false||root.GetProperty("apiMajor").GetInt32()!=1||(root.GetProperty("apiMinor").GetInt32() is <0 or >1))throw new InvalidDataException("view-api");
        var ids=new HashSet<string>();int count=0;Node(root.GetProperty("root"),0);
        void Node(JsonElement node,int depth) {
            if(depth>16||++count>1024||node.ValueKind!=JsonValueKind.Object)throw new InvalidDataException("view-budget");
            var properties=node.EnumerateObject().ToArray();
            if(properties.Select(p=>p.Name).Distinct().Count()!=properties.Length||properties.Any(p=>!Fields.Contains(p.Name)))throw new InvalidDataException("view-field");
            if(!node.TryGetProperty("kind",out var kind)||!Kinds.Contains(kind.GetString()??""))throw new InvalidDataException("view-kind");
            if(!node.TryGetProperty("id",out var id)||!Token(id.GetString())||!ids.Add(id.GetString()!))throw new InvalidDataException("view-id");
            foreach(var p in properties) {
                if(p.Name is "text" or "value") { if(p.Value.ValueKind!=JsonValueKind.String||Encoding.UTF8.GetByteCount(p.Value.GetString()!)>8192)throw new InvalidDataException("view-string"); }
                if(p.Name=="event"&&(!Token(p.Value.GetString())||kind.GetString() is not ("button" or "input" or "select" or "check")))throw new InvalidDataException("view-event");
                if(p.Name=="role"&&!(root.GetProperty("apiMinor").GetInt32()==0?LegacyRoles:Roles).Contains(p.Value.GetString()??""))throw new InvalidDataException("view-role");
                if(p.Name=="style"&&!Styles.Contains(p.Value.GetString()??""))throw new InvalidDataException("view-style");
                if(p.Name=="enabled"&&p.Value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))throw new InvalidDataException("view-enabled");
                if(p.Name=="columns"&&(!p.Value.TryGetInt32(out var cols)||cols is <1 or >8))throw new InvalidDataException("view-columns");
                if(p.Name=="number"&&(!p.Value.TryGetDouble(out var number)||!double.IsFinite(number)||number is <0 or >100))throw new InvalidDataException("view-number");
                if(p.Name=="options") { if(p.Value.ValueKind!=JsonValueKind.Array||p.Value.GetArrayLength()>64||p.Value.EnumerateArray().Any(v=>v.ValueKind!=JsonValueKind.String||v.GetString()!.Length>256))throw new InvalidDataException("view-options"); }
                if(p.Name=="children") { if(p.Value.ValueKind!=JsonValueKind.Array||kind.GetString() is not ("column" or "row" or "grid" or "frame"))throw new InvalidDataException("view-children");foreach(var child in p.Value.EnumerateArray())Node(child,depth+1); }
            }
            if(kind.GetString()=="image"&&(!node.TryGetProperty("value",out var asset)||!Token(asset.GetString())||!node.TryGetProperty("text",out var alt)||string.IsNullOrWhiteSpace(alt.GetString())))throw new InvalidDataException("view-image");
        }
    }
    static bool Token(string? value)=>value is {Length:>0 and <=128}&&value.All(c=>char.IsAsciiLetterOrDigit(c)||c is '.' or ':' or '-' or '_');
}
