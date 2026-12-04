using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
namespace MediaHub.Infrastructure;

public interface IPeerIdentity : IDisposable {
    Guid DeviceId {get;}
    string SpkiSha256 {get;}
    byte[] CertificateDer {get;}
    bool Persistent {get;}
    string? StorageNotice {get;}
    IPeerTlsTransport Transport {get;}
}
public sealed class PeerIdentityUnavailableException(string code):Exception(code){public string Code {get;}=code;}

public sealed class DesktopPeerIdentity : IPeerIdentity {
    sealed record Reference(Guid DeviceId,string Owner,string Store,string KeyRef,string Certificate);
    readonly ECDsa key;
    readonly X509Certificate2 certificate;
    readonly Reference reference;
    public Guid DeviceId=>reference.DeviceId;
    public string SpkiSha256 {get;}
    public byte[] CertificateDer=>certificate.RawData;
    public bool Persistent {get;}
    public string? StorageNotice {get;}
    public IPeerTlsTransport Transport {get;}
    internal X509Certificate2 Certificate=>certificate;
    DesktopPeerIdentity(ECDsa key,X509Certificate2 certificate,Reference reference,bool persistent,string? notice){this.key=key;this.certificate=certificate;this.reference=reference;Persistent=persistent;StorageNotice=notice;SpkiSha256=PeerCertificates.Pin(certificate);Transport=new DesktopPeerTlsTransport(certificate);}
    static string Owner(string profile){var path=Path.TrimEndingDirectorySeparator(Path.GetFullPath(profile));if(OperatingSystem.IsWindows())path=path.ToUpperInvariant();return SyncWire.Hash(Encoding.UTF8.GetBytes(path));}
    static X509Certificate2 NewCertificate(ECDsa key,Guid device){
        var request=new CertificateRequest("CN=MediaHub-"+device.ToString("N"),key,HashAlgorithmName.SHA256);request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false,false,0,true));request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature,true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension(new OidCollection{new("1.3.6.1.5.5.7.3.1"),new("1.3.6.1.5.5.7.3.2")},false));return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5),DateTimeOffset.UtcNow.AddYears(5));
    }
    static DesktopPeerIdentity Ephemeral(string notice){var key=ECDsa.Create(ECCurve.NamedCurves.nistP256);var id=Guid.NewGuid();var cert=NewCertificate(key,id);return new(key,cert,new(id,"","session","",Convert.ToBase64String(cert.RawData)),false,notice);}
    public static async Task<DesktopPeerIdentity> OpenAsync(string profile,bool allowSessionOnly=false,CancellationToken ct=default){
        var owner=Owner(profile);var path=Path.Combine(Path.GetFullPath(profile),"peer-identity.json");Reference? reference=null;
        if(File.Exists(path)){
            if(new FileInfo(path).Length>16384)throw new PeerIdentityUnavailableException("invalid-identity-reference");reference=JsonSerializer.Deserialize<Reference>(await File.ReadAllTextAsync(path,ct));
            if(reference==null||reference.DeviceId==Guid.Empty||reference.Owner!=owner||reference.KeyRef.Length is <1 or >128)throw new PeerIdentityUnavailableException("identity-profile-mismatch");
        }
        if(OperatingSystem.IsWindows())return await OpenWindowsAsync(path,owner,reference,ct);
        if(!OperatingSystem.IsLinux())throw new PlatformNotSupportedException("Native Android Keystore adapter required");
        try{
            ECDsa key;Guid id;string keyRef;
            if(reference!=null){if(reference.Store!="secret-service")throw new PeerIdentityUnavailableException("identity-store-mismatch");keyRef=reference.KeyRef;id=reference.DeviceId;var secret=await SecretTool("lookup",keyRef,null,ct);if(string.IsNullOrEmpty(secret))throw new PeerIdentityUnavailableException("identity-key-unavailable");var bytes=Convert.FromBase64String(secret);try{key=ECDsa.Create();key.ImportPkcs8PrivateKey(bytes,out int read);if(read!=bytes.Length){key.Dispose();throw new PeerIdentityUnavailableException("invalid-protected-key");}}finally{CryptographicOperations.ZeroMemory(bytes);}}
            else{
                id=Guid.NewGuid();keyRef="mediahub-"+Guid.NewGuid().ToString("N");key=ECDsa.Create(ECCurve.NamedCurves.nistP256);var bytes=key.ExportPkcs8PrivateKey();try{await SecretTool("store",keyRef,Convert.ToBase64String(bytes),ct);var readback=await SecretTool("lookup",keyRef,null,ct);if(readback==null||!CryptographicOperations.FixedTimeEquals(Convert.FromBase64String(readback),bytes))throw new PeerIdentityUnavailableException("identity-store-verification-failed");}catch{key.Dispose();throw;}finally{CryptographicOperations.ZeroMemory(bytes);}
            }
            X509Certificate2 cert;try{cert=reference==null?NewCertificate(key,id):Attach(reference,key);}catch{key.Dispose();throw;}
            var next=new Reference(id,owner,"secret-service",keyRef,Convert.ToBase64String(cert.RawData));try{if(reference==null)await SaveReference(path,next,ct);}catch{cert.Dispose();key.Dispose();throw;}
            return new(key,cert,next,true,null);
        }catch(Exception e)when(allowSessionOnly&&e is not OperationCanceledException and not OutOfMemoryException){return Ephemeral("Защищённое хранилище ключей недоступно. Привязка действует только до закрытия приложения.");}
    }
    static X509Certificate2 Attach(Reference reference,ECDsa key){using var publicCertificate=X509CertificateLoader.LoadCertificate(Convert.FromBase64String(reference.Certificate));if(key.KeySize!=256)throw new PeerIdentityUnavailableException("identity-key-algorithm");return publicCertificate.CopyWithPrivateKey(key);}
    [SupportedOSPlatform("windows")]
    static async Task<DesktopPeerIdentity> OpenWindowsAsync(string path,string owner,Reference? reference,CancellationToken ct){
        string alias=reference?.KeyRef??"MediaHub."+Guid.NewGuid().ToString("N");if(reference!=null&&reference.Store!="cng")throw new PeerIdentityUnavailableException("identity-store-mismatch");
        CngKey native;
        try{native=reference==null?CngKey.Create(CngAlgorithm.ECDsaP256,alias,new CngKeyCreationParameters{Provider=CngProvider.MicrosoftSoftwareKeyStorageProvider,ExportPolicy=CngExportPolicies.None,KeyUsage=CngKeyUsages.Signing}):CngKey.Open(alias,CngProvider.MicrosoftSoftwareKeyStorageProvider);}
        catch(CryptographicException){throw new PeerIdentityUnavailableException("identity-key-unavailable");}
        using(native){
            if(native.ExportPolicy!=CngExportPolicies.None||native.Algorithm!=CngAlgorithm.ECDsaP256)throw new PeerIdentityUnavailableException("identity-key-policy");
            var key=new ECDsaCng(native);X509Certificate2? cert=null;
            try{var id=reference?.DeviceId??Guid.NewGuid();cert=reference==null?NewCertificate(key,id):Attach(reference,key);var next=new Reference(id,owner,"cng",alias,Convert.ToBase64String(cert.RawData));if(reference==null)await SaveReference(path,next,ct);return new(key,cert,next,true,null);}
            catch{cert?.Dispose();key.Dispose();if(reference==null)native.Delete();throw;}
        }
    }
    static async Task SaveReference(string path,Reference reference,CancellationToken ct){
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";try{await using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){await JsonSerializer.SerializeAsync(file,reference,cancellationToken:ct);await file.FlushAsync(ct);file.Flush(true);}File.Move(temp,path,false);}finally{if(File.Exists(temp))File.Delete(temp);}
    }
    static async Task<string?> SecretTool(string action,string keyRef,string? secret,CancellationToken ct){
        if(!File.Exists("/usr/bin/secret-tool"))throw new PeerIdentityUnavailableException("secret-service-unavailable");
        var start=new ProcessStartInfo("/usr/bin/secret-tool"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};start.ArgumentList.Add(action);if(action=="store")start.ArgumentList.Add("--label=Media Hub device identity");start.ArgumentList.Add("application");start.ArgumentList.Add("media-hub");start.ArgumentList.Add("identity");start.ArgumentList.Add(keyRef);
        using var process=new Process{StartInfo=start};using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);deadline.CancelAfter(TimeSpan.FromSeconds(10));process.Start();
        try{
            var output=ReadBounded(process.StandardOutput,16384,deadline.Token);var errors=ReadBounded(process.StandardError,16384,deadline.Token);if(secret!=null)await process.StandardInput.WriteAsync(secret.AsMemory(),deadline.Token);process.StandardInput.Close();await process.WaitForExitAsync(deadline.Token);var value=await output;_ =await errors;
            if(process.ExitCode!=0){if(action=="lookup"&&process.ExitCode==1&&value.Length==0)return null;throw new PeerIdentityUnavailableException("secret-service-unavailable");}return value.TrimEnd('\r','\n');
        }catch{try{if(!process.HasExited)process.Kill(true);}catch(InvalidOperationException){}throw;}
    }
    static async Task<string> ReadBounded(StreamReader reader,int maximum,CancellationToken ct){var result=new StringBuilder();var buffer=new char[1024];int n;while((n=await reader.ReadAsync(buffer,ct))>0){if(result.Length+n>maximum)throw new PeerIdentityUnavailableException("secret-service-response-quota");result.Append(buffer,0,n);}return result.ToString();}
    public void Dispose(){certificate.Dispose();key.Dispose();}
    // Explicit user/profile removal or an owned QA identity cleanup only.
    internal void DeleteOwnedWindowsKey(){if(OperatingSystem.IsWindows()&&Persistent&&reference.Store=="cng"){using var native=CngKey.Open(reference.KeyRef,CngProvider.MicrosoftSoftwareKeyStorageProvider);native.Delete();}}
}

internal static class PeerCertificates {
    internal static string Pin(X509Certificate2 certificate){using var key=certificate.GetECDsaPublicKey()??throw new PeerIdentityUnavailableException("peer-key-algorithm");var parameters=key.ExportParameters(false);if(key.KeySize!=256||parameters.Curve.Oid.Value!="1.2.840.10045.3.1.7")throw new PeerIdentityUnavailableException("peer-key-algorithm");return SyncWire.Hash(key.ExportSubjectPublicKeyInfo());}
    internal static string Validate(X509Certificate? certificate){
        if(certificate==null)throw new PeerIdentityUnavailableException("missing-peer-certificate");using var cert=X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());var now=DateTime.UtcNow;if(cert.NotBefore.ToUniversalTime()>now||cert.NotAfter.ToUniversalTime()<now)throw new PeerIdentityUnavailableException("peer-certificate-expired");
        foreach(var usage in cert.Extensions.OfType<X509KeyUsageExtension>())if(!usage.KeyUsages.HasFlag(X509KeyUsageFlags.DigitalSignature))throw new PeerIdentityUnavailableException("peer-key-usage");return Pin(cert);
    }
    internal static bool Matches(string actual,string expected)=>IsPin(actual)&&IsPin(expected)&&CryptographicOperations.FixedTimeEquals(Convert.FromHexString(actual),Convert.FromHexString(expected));
    internal static bool IsPin(string? value)=>value is {Length:64}&&value.All(c=>char.IsAsciiHexDigit(c)&&!char.IsAsciiLetterLower(c));
}
