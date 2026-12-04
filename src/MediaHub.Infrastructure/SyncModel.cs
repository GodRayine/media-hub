using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace MediaHub.Infrastructure;

// Transport-independent v1 journal. Authorization belongs to the peer broker;
// callers must pass the authenticated relay principal, never a body-supplied ID.
public sealed record SyncActor(Guid Device,Guid Epoch,string Dataset);
public sealed record SyncFrontier(SyncActor Actor,string Counter);
public sealed record SyncOperation(Guid Id,SyncActor Actor,string Counter,string EntityKind,string EntityId,
    SyncFrontier[] Context,JsonElement Payload,string PayloadSha256,DateTimeOffset CreatedUtc);
public sealed record SyncRegister(string Dataset,string Kind,string EntityId,SyncOperation[] Heads,Guid Preferred);
public sealed record SyncImport(SyncFrontier[] Ack,int Added,int Projected,int Pending,bool QuotaWarning);
public sealed record SyncPage(SyncOperation[] Operations,long After,bool More);
public sealed record SyncJournalInfo(long Bytes,int Operations,int Pending,bool QuotaWarning,Guid Epoch);
public sealed class SyncProtocolException(string code):Exception(code){public string Code {get;}=code;}

internal static class SyncWire {
    internal const int MaxPage=1024*1024,MaxOperation=768*1024;
    internal static readonly string[] Datasets=["progress","documents","settings","sources"];
    internal static long Counter(string value,bool zero=false){
        if(value==null||!long.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out var number)||number<(zero?0:1)||value!=number.ToString(CultureInfo.InvariantCulture))throw new SyncProtocolException("invalid-counter");return number;
    }
    internal static void Actor(SyncActor actor){if(actor==null||actor.Device==Guid.Empty||actor.Epoch==Guid.Empty||!Datasets.Contains(actor.Dataset))throw new SyncProtocolException("invalid-actor");}
    internal static string ActorKey(SyncActor actor)=>actor.Device.ToString("N")+actor.Epoch.ToString("N")+":"+actor.Dataset;
    internal static string EntityKey(SyncOperation op)=>op.EntityKind+":"+op.EntityId;
    internal static byte[] Canonical(JsonElement element){
        using var buffer=new MemoryStream();using(var writer=new Utf8JsonWriter(buffer))Write(writer,element,0);return buffer.ToArray();
    }
    static void Write(Utf8JsonWriter writer,JsonElement value,int depth){
        if(depth>32)throw new SyncProtocolException("json-depth");
        switch(value.ValueKind){
            case JsonValueKind.Object:
                writer.WriteStartObject();var properties=value.EnumerateObject().ToArray();if(properties.Select(p=>p.Name).Distinct(StringComparer.Ordinal).Count()!=properties.Length)throw new SyncProtocolException("duplicate-json-key");
                foreach(var p in properties.OrderBy(p=>p.Name,StringComparer.Ordinal)){writer.WritePropertyName(p.Name);Write(writer,p.Value,depth+1);}writer.WriteEndObject();break;
            case JsonValueKind.Array:writer.WriteStartArray();foreach(var child in value.EnumerateArray())Write(writer,child,depth+1);writer.WriteEndArray();break;
            case JsonValueKind.Undefined:throw new SyncProtocolException("invalid-json");
            default:value.WriteTo(writer);break;
        }
    }
    internal static string Hash(ReadOnlySpan<byte> bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
    internal static string Json<T>(T value)=>Encoding.UTF8.GetString(Canonical(JsonSerializer.SerializeToElement(value)));
    internal static SyncOperation Validate(SyncOperation op){
        Actor(op.Actor);long counter=Counter(op.Counter);
        if(op.Id==Guid.Empty||op.EntityKind==null||op.EntityKind.Length is <1 or >48||op.EntityKind.Any(c=>!(char.IsAsciiLetterLower(c)||c=='-'))||op.EntityId==null||op.EntityId.Length is <1 or >128||op.EntityId.Any(char.IsControl)||op.Context==null||op.Context.Length>4096||op.CreatedUtc==default||op.CreatedUtc.Offset!=TimeSpan.Zero)throw new SyncProtocolException("invalid-operation");
        var actors=new HashSet<string>(StringComparer.Ordinal);long previous=0;
        foreach(var entry in op.Context){Actor(entry.Actor);if(entry.Actor.Dataset!=op.Actor.Dataset||!actors.Add(ActorKey(entry.Actor)))throw new SyncProtocolException("invalid-context");var n=Counter(entry.Counter);if(entry.Actor==op.Actor)previous=n;}
        if(previous!=counter-1)throw new SyncProtocolException("invalid-self-context");
        var payload=Canonical(op.Payload);if(op.PayloadSha256!=Hash(payload))throw new SyncProtocolException("payload-hash-mismatch");
        var normalized=op with{Payload=JsonSerializer.Deserialize<JsonElement>(payload),Context=op.Context.OrderBy(c=>ActorKey(c.Actor),StringComparer.Ordinal).ToArray()};
        if(Encoding.UTF8.GetByteCount(Json(normalized))>MaxOperation)throw new SyncProtocolException("operation-quota");return normalized;
    }
    internal static bool Observes(SyncOperation value,SyncOperation other)=>value.Context.Any(c=>c.Actor==other.Actor&&Counter(c.Counter)>=Counter(other.Counter));
}
