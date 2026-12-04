using System.Net;
using Java.Security;
using Java.Security.Cert;
using Javax.Net.Ssl;
using MediaHub.Infrastructure;
namespace MediaHub.Android;

sealed class AndroidPeerTlsTransport(AndroidPeerIdentity identity):IPeerTlsTransport {
    sealed class KeyManager(AndroidPeerIdentity identity):Java.Lang.Object,IX509KeyManager {
        const string Alias="identity";
        public string? ChooseClientAlias(string[]? keyType,IPrincipal[]? issuers,Java.Net.Socket? socket)=>keyType?.Contains("EC")==true?Alias:null;
        public string? ChooseServerAlias(string? keyType,IPrincipal[]? issuers,Java.Net.Socket? socket)=>keyType=="EC"?Alias:null;
        public string[]? GetClientAliases(string? keyType,IPrincipal[]? issuers)=>keyType=="EC"?[Alias]:null;
        public string[]? GetServerAliases(string? keyType,IPrincipal[]? issuers)=>keyType=="EC"?[Alias]:null;
        public X509Certificate[]? GetCertificateChain(string? alias)=>alias==Alias?[identity.NativeCertificate]:null;
        public IPrivateKey? GetPrivateKey(string? alias)=>alias==Alias?identity.NativeKey:null;
    }
    sealed class TrustManager(Func<string,bool> allow):Java.Lang.Object,IX509TrustManager {
        public X509Certificate[] GetAcceptedIssuers()=>[];
        public void CheckClientTrusted(X509Certificate[]? chain,string? authType)=>Check(chain);
        public void CheckServerTrusted(X509Certificate[]? chain,string? authType)=>Check(chain);
        void Check(X509Certificate[]? chain){if(chain is not {Length:>0 and <=4})throw new CertificateException("Missing peer certificate");try{using var cert=System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadCertificate(chain[0].GetEncoded()??throw new CertificateException("Missing certificate bytes"));var pin=PeerCertificates.Validate(cert);if(!allow(pin))throw new CertificateException("Peer pin not authorized");}catch(Exception e)when(e is not CertificateException and not OutOfMemoryException){throw new CertificateException("Peer certificate rejected");}}
    }
    SSLContext Context(Func<string,bool> allow){var context=SSLContext.GetInstance("TLSv1.3")!;context.Init([new KeyManager(identity)],[new TrustManager(allow)],new SecureRandom());return context;}
    static string Remote(SSLSocket socket){var chain=socket.Session!.GetPeerCertificates();if(chain is not {Length:>0 and <=4})throw new CertificateException("Missing peer certificate");using var cert=System.Security.Cryptography.X509Certificates.X509CertificateLoader.LoadCertificate(chain[0].GetEncoded()??throw new CertificateException("Missing certificate bytes"));if(socket.Session.Protocol!="TLSv1.3")throw new System.Security.Authentication.AuthenticationException("TLS1.3 required");return PeerCertificates.Validate(cert);}
    public Task<PeerTlsConnection> ConnectAsync(string host,int port,string expectedSpki,CancellationToken ct)=>Task.Run(()=>{
        if(!PeerCertificates.IsPin(expectedSpki)||port is <1 or >65535)throw new ArgumentException("Invalid peer endpoint/pin");using var context=Context(pin=>PeerCertificates.Matches(pin,expectedSpki));var raw=new Java.Net.Socket();SSLSocket? socket=null;
        using var cancel=ct.Register(()=>{try{raw.Close();socket?.Close();}catch(Java.IO.IOException){}});
        try{ct.ThrowIfCancellationRequested();raw.Connect(new Java.Net.InetSocketAddress(host,port),30000);socket=(SSLSocket)context.SocketFactory!.CreateSocket(raw,host,port,true)!;socket.SetEnabledProtocols(["TLSv1.3"]);socket.UseClientMode=true;socket.SoTimeout=30000;socket.StartHandshake();ct.ThrowIfCancellationRequested();string pin=Remote(socket);if(!PeerCertificates.Matches(pin,expectedSpki))throw new System.Security.Authentication.AuthenticationException("Wrong peer pin");return new PeerTlsConnection(new SocketStream(socket),pin,socket);}
        catch{socket?.Close();socket?.Dispose();raw.Close();raw.Dispose();throw;}
    },ct);
    public IPeerTlsListener Listen(IPAddress address,int port,Func<string,bool> acceptSpki)=>new Listener(Context(acceptSpki),address,port);
    sealed class Listener:IPeerTlsListener {
        readonly SSLContext context;readonly SSLServerSocket server;
        public int Port=>server.LocalPort;
        internal Listener(SSLContext context,IPAddress address,int port){this.context=context;server=(SSLServerSocket)context.ServerSocketFactory!.CreateServerSocket(port,32,Java.Net.InetAddress.GetByName(address.ToString()))!;server.SetEnabledProtocols(["TLSv1.3"]);server.NeedClientAuth=true;}
        public Task<PeerTlsConnection> AcceptAsync(CancellationToken ct)=>Task.Run(()=>{
            // Cancel closes the owned listener; per-request deadlines close the
            // accepted native socket, interrupting a blocking JSSE handshake.
            using var cancelAccept=ct.Register(()=>{try{server.Close();}catch(Java.IO.IOException){}});SSLSocket? socket=null;
            try{ct.ThrowIfCancellationRequested();socket=(SSLSocket)server.Accept()!;using var cancel=ct.Register(()=>{try{socket.Close();}catch(Java.IO.IOException){}});socket.SoTimeout=30000;socket.SetEnabledProtocols(["TLSv1.3"]);socket.UseClientMode=false;socket.NeedClientAuth=true;socket.StartHandshake();ct.ThrowIfCancellationRequested();return new PeerTlsConnection(new SocketStream(socket),Remote(socket),socket);}
            catch{socket?.Close();socket?.Dispose();throw;}
        },ct);
        public ValueTask DisposeAsync(){server.Close();server.Dispose();context.Dispose();return ValueTask.CompletedTask;}
    }
    sealed class SocketStream(SSLSocket socket):Stream {
        readonly Stream input=socket.InputStream!;readonly Stream output=socket.OutputStream!;
        public override bool CanRead=>true;public override bool CanWrite=>true;public override bool CanSeek=>false;public override long Length=>throw new NotSupportedException();public override long Position{get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override int Read(byte[] buffer,int offset,int count)=>Math.Max(0,input.Read(buffer,offset,count));
        public override void Write(byte[] buffer,int offset,int count)=>output.Write(buffer,offset,count);
        public override void Flush()=>output.Flush();
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken ct=default){if(buffer.Length==0)return 0;var bytes=new byte[Math.Min(buffer.Length,1024*1024)];using var cancel=ct.Register(()=>{try{socket.Close();}catch(Java.IO.IOException){}});int n=await Task.Run(()=>Read(bytes,0,bytes.Length),ct);ct.ThrowIfCancellationRequested();bytes.AsMemory(0,n).CopyTo(buffer);return n;}
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer,CancellationToken ct=default){using var cancel=ct.Register(()=>{try{socket.Close();}catch(Java.IO.IOException){}});for(int offset=0;offset<buffer.Length;){var bytes=buffer.Slice(offset,Math.Min(1024*1024,buffer.Length-offset)).ToArray();await Task.Run(()=>Write(bytes,0,bytes.Length),ct);ct.ThrowIfCancellationRequested();offset+=bytes.Length;}}
        public override Task FlushAsync(CancellationToken ct)=>Task.Run(Flush,ct);
        public override long Seek(long offset,SeekOrigin origin)=>throw new NotSupportedException();public override void SetLength(long value)=>throw new NotSupportedException();
        protected override void Dispose(bool disposing){if(disposing){socket.Close();input.Dispose();output.Dispose();}base.Dispose(disposing);}
    }
}
