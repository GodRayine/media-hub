using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
namespace MediaHub.Infrastructure;

public interface IPeerTlsTransport {
    Task<PeerTlsConnection> ConnectAsync(string host,int port,string expectedSpki,CancellationToken ct);
    IPeerTlsListener Listen(IPAddress address,int port,Func<string,bool> acceptSpki);
}
public interface IPeerTlsListener : IAsyncDisposable {
    int Port {get;}
    Task<PeerTlsConnection> AcceptAsync(CancellationToken ct);
}
public sealed class PeerTlsConnection(Stream stream,string remoteSpki,IDisposable owner):IAsyncDisposable {
    public Stream Stream {get;}=stream;
    public string RemoteSpki {get;}=remoteSpki;
    public async ValueTask DisposeAsync(){try{await Stream.DisposeAsync();}finally{owner.Dispose();}}
    public void Abort(){try{owner.Dispose();}finally{Stream.Dispose();}}
}

internal sealed class DesktopPeerTlsTransport(X509Certificate2 identity):IPeerTlsTransport {
    static CancellationTokenSource Deadline(CancellationToken ct){var result=CancellationTokenSource.CreateLinkedTokenSource(ct);result.CancelAfter(TimeSpan.FromSeconds(30));return result;}
    public async Task<PeerTlsConnection> ConnectAsync(string host,int port,string expectedSpki,CancellationToken ct){
        if(host.Length is <1 or >253||port is <1 or >65535||!PeerCertificates.IsPin(expectedSpki))throw new ArgumentException("Invalid peer endpoint/pin");var client=new TcpClient();SslStream? tls=null;using var timeout=Deadline(ct);
        try{
            await client.ConnectAsync(host,port,timeout.Token);string? remote=null;tls=new SslStream(client.GetStream(),false);
            await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions{TargetHost=host,ClientCertificates=new X509CertificateCollection{identity},LocalCertificateSelectionCallback=(_,_,_,_,_)=>identity,EnabledSslProtocols=SslProtocols.Tls13,AllowRenegotiation=false,AllowTlsResume=false,CertificateRevocationCheckMode=X509RevocationMode.NoCheck,RemoteCertificateValidationCallback=(_,certificate,_,_)=>{try{var pin=PeerCertificates.Validate(certificate);if(!PeerCertificates.Matches(pin,expectedSpki))return false;remote=pin;return true;}catch(Exception e)when(e is not OutOfMemoryException){return false;}},ApplicationProtocols=[SslApplicationProtocol.Http11]},timeout.Token);
            if(tls.SslProtocol!=SslProtocols.Tls13||!tls.IsMutuallyAuthenticated||remote==null)throw new AuthenticationException("Mutual TLS required");return new(tls,remote,client);
        }catch{tls?.Dispose();client.Dispose();throw;}
    }
    public IPeerTlsListener Listen(IPAddress address,int port,Func<string,bool> acceptSpki)=>new Listener(identity,address,port,acceptSpki);
    sealed class Listener:IPeerTlsListener {
        readonly X509Certificate2 identity;readonly Func<string,bool> accept;readonly TcpListener listener;readonly CancellationTokenSource lifetime=new();
        public int Port=>((IPEndPoint)listener.LocalEndpoint).Port;
        internal Listener(X509Certificate2 identity,IPAddress address,int port,Func<string,bool> accept){this.identity=identity;this.accept=accept;listener=new(address,port);listener.Start(32);}
        public async Task<PeerTlsConnection> AcceptAsync(CancellationToken ct){
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct,lifetime.Token);var client=await listener.AcceptTcpClientAsync(timeout.Token);timeout.CancelAfter(TimeSpan.FromSeconds(30));SslStream? tls=null;
            try{string? remote=null;tls=new(client.GetStream(),false);await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions{ServerCertificate=identity,ClientCertificateRequired=true,EnabledSslProtocols=SslProtocols.Tls13,AllowRenegotiation=false,AllowTlsResume=false,CertificateRevocationCheckMode=X509RevocationMode.NoCheck,RemoteCertificateValidationCallback=(_,certificate,_,_)=>{try{var pin=PeerCertificates.Validate(certificate);if(!accept(pin))return false;remote=pin;return true;}catch(Exception e)when(e is not OutOfMemoryException){return false;}},ApplicationProtocols=[SslApplicationProtocol.Http11]},timeout.Token);if(tls.SslProtocol!=SslProtocols.Tls13||!tls.IsMutuallyAuthenticated||remote==null)throw new AuthenticationException("Mutual TLS required");return new(tls,remote,client);}
            catch{tls?.Dispose();client.Dispose();throw;}
        }
        public ValueTask DisposeAsync(){lifetime.Cancel();listener.Stop();lifetime.Dispose();return ValueTask.CompletedTask;}
    }
}
