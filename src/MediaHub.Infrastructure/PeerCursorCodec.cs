using System.Security.Cryptography;
using System.Text.Json;
namespace MediaHub.Infrastructure;

internal sealed record PeerCursor(Guid Peer,string Pin,long Version,string Dataset,long After,Guid Generation,long Expires);
// Authenticated opaque state avoids retaining an unbounded cursor dictionary.
// A process-local key intentionally invalidates all cursors on server restart.
internal sealed class PeerCursorCodec : IDisposable {
    readonly byte[] key=RandomNumberGenerator.GetBytes(32);
    internal static bool IsToken(string? token)=>token is {Length:>40 and <=1024}&&token.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_');
    internal string Encode(PeerCursor value){
        byte[] plain=JsonSerializer.SerializeToUtf8Bytes(value),nonce=RandomNumberGenerator.GetBytes(12),cipher=new byte[plain.Length],tag=new byte[16];
        using var aes=new AesGcm(key,16);aes.Encrypt(nonce,plain,cipher,tag);
        return Convert.ToBase64String(nonce.Concat(tag).Concat(cipher).ToArray()).TrimEnd('=').Replace('+','-').Replace('/','_');
    }
    internal PeerCursor Decode(string token,PeerAccessLease lease,string dataset){
        try{
            if(!IsToken(token))throw new SyncProtocolException("resync-required");
            var raw=token.Replace('-','+').Replace('_','/');var bytes=Convert.FromBase64String(raw+new string('=',(4-raw.Length%4)%4));
            if(bytes.Length<29)throw new SyncProtocolException("resync-required");var plain=new byte[bytes.Length-28];
            using var aes=new AesGcm(key,16);aes.Decrypt(bytes.AsSpan(0,12),bytes.AsSpan(28),bytes.AsSpan(12,16),plain);
            var value=PeerHttp.Json<PeerCursor>(plain);
            if(value.Peer!=lease.Peer.DeviceId||value.Pin!=lease.Peer.SpkiSha256||value.Version!=lease.Peer.Version||value.Dataset!=dataset||value.After<0||value.Expires<=DateTimeOffset.UtcNow.ToUnixTimeSeconds())throw new SyncProtocolException("resync-required");return value;
        }catch(Exception e)when(e is CryptographicException or JsonException or FormatException){throw new SyncProtocolException("resync-required");}
    }
    public void Dispose()=>CryptographicOperations.ZeroMemory(key);
}
