using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Android.Security.Keystore;
using Android.Runtime;
using Java.Security;
using Java.Security.Spec;
using Javax.Security.Auth.X500;
using MediaHub.Infrastructure;
namespace MediaHub.Android;

// Private key stays in AndroidKeyStore. Native JSSE consumes its key handle;
// no PKCS8/PFX bridge to .NET SslStream is used.
sealed class AndroidPeerIdentity : IPeerIdentity {
    sealed record Reference(Guid DeviceId,string Owner,string Alias,string Spki);
    readonly KeyStore store;readonly Reference reference;
    internal readonly Java.Security.Cert.X509Certificate NativeCertificate;
    internal readonly IPrivateKey NativeKey;
    public Guid DeviceId=>reference.DeviceId;
    public string SpkiSha256=>reference.Spki;
    public byte[] CertificateDer=>NativeCertificate.GetEncoded()??throw new PeerIdentityUnavailableException("identity-certificate-unavailable");
    public bool Persistent=>true;
    public string? StorageNotice=>null;
    public IPeerTlsTransport Transport {get;}
    AndroidPeerIdentity(KeyStore store,Reference reference,Java.Security.Cert.X509Certificate certificate,IPrivateKey key){this.store=store;this.reference=reference;NativeCertificate=certificate;NativeKey=key;Transport=new AndroidPeerTlsTransport(this);}
    internal static async Task<AndroidPeerIdentity> OpenAsync(string profile,CancellationToken ct=default){
        var path=Path.Combine(profile,"peer-identity.json");var owner=SyncWire.Hash(Encoding.UTF8.GetBytes(Path.GetFullPath(profile)));Reference? reference=null;if(File.Exists(path)){if(new FileInfo(path).Length>4096)throw new PeerIdentityUnavailableException("invalid-identity-reference");reference=JsonSerializer.Deserialize<Reference>(await File.ReadAllTextAsync(path,ct));if(reference==null||reference.Owner!=owner||reference.DeviceId==Guid.Empty||!reference.Alias.StartsWith("mediahub.identity.",StringComparison.Ordinal)||reference.Alias.Length>100)throw new PeerIdentityUnavailableException("identity-profile-mismatch");}
        var store=KeyStore.GetInstance("AndroidKeyStore")!;store.Load(null);string alias=reference?.Alias??"mediahub.identity."+Guid.NewGuid().ToString("N");bool created=reference==null;
        try{
            var id=reference?.DeviceId??Guid.NewGuid();if(created){using var generator=KeyPairGenerator.GetInstance(KeyProperties.KeyAlgorithmEc!,"AndroidKeyStore")!;using var subject=new X500Principal("CN=MediaHub-"+id.ToString("N"));using var before=new Java.Util.Date(DateTimeOffset.UtcNow.AddMinutes(-5).ToUnixTimeMilliseconds());using var after=new Java.Util.Date(DateTimeOffset.UtcNow.AddYears(5).ToUnixTimeMilliseconds());
                using var parameters=new KeyGenParameterSpec.Builder(alias,KeyStorePurpose.Sign|KeyStorePurpose.Verify).SetAlgorithmParameterSpec(new ECGenParameterSpec("secp256r1"))!.SetDigests(KeyProperties.DigestSha256!)!.SetCertificateSubject(subject)!.SetCertificateNotBefore(before)!.SetCertificateNotAfter(after)!.SetUserAuthenticationRequired(false)!.Build()!;generator.Initialize(parameters);using var pair=generator.GenerateKeyPair();
            }
            // Interface wrappers returned by GetKey need a JNI checked cast;
            // CLR 'as' may only see IKeyInvoker for an AndroidKeyStore provider.
            var key=store.GetKey(alias,null).JavaCast<IPrivateKey>()??throw new PeerIdentityUnavailableException("identity-key-unavailable");var certificate=store.GetCertificate(alias).JavaCast<Java.Security.Cert.X509Certificate>()??throw new PeerIdentityUnavailableException("identity-certificate-unavailable");
            try{if(key.GetEncoded()!=null)throw new PeerIdentityUnavailableException("identity-key-exportable");using var publicCertificate=System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadCertificate(certificate.GetEncoded()??throw new PeerIdentityUnavailableException("identity-certificate-unavailable"));string pin=PeerCertificates.Pin(publicCertificate);if(reference!=null&&reference.Spki!=pin)throw new PeerIdentityUnavailableException("identity-key-mismatch");var next=new Reference(id,owner,alias,pin);
                if(created){Directory.CreateDirectory(profile);string temporary=path+".tmp";try{await using(var file=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None)){await JsonSerializer.SerializeAsync(file,next,cancellationToken:ct);await file.FlushAsync(ct);file.Flush(true);}File.Move(temporary,path,false);}finally{if(File.Exists(temporary))File.Delete(temporary);}}
                return new(store,next,certificate,key);
            }catch{key.Dispose();certificate.Dispose();throw;}
        }catch{if(created&&store.ContainsAlias(alias))store.DeleteEntry(alias);store.Dispose();throw;}
    }
    public void Dispose(){NativeCertificate.Dispose();NativeKey.Dispose();store.Dispose();}
}
