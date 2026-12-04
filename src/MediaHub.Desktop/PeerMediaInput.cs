using System.Buffers;
using System.Runtime.InteropServices;
using LibVLCSharp.Shared;
namespace MediaHub.Desktop;

// Exceptions must not escape a native VLC callback. A lost peer is an input
// error, and the player retains its last position for an explicit retry.
sealed class PeerMediaInput(Stream stream) : MediaInput {
    volatile bool failed;
    internal bool Failed=>failed;
    public override bool Open(out ulong size){try{size=(ulong)stream.Length;return stream.CanRead;}catch(Exception e)when(e is not OutOfMemoryException){failed=true;size=0;return false;}}
    public override int Read(IntPtr buffer,uint length){
        byte[] bytes=ArrayPool<byte>.Shared.Rent((int)Math.Min(length,1024*1024));
        try{int read=stream.Read(bytes,0,(int)Math.Min(length,1024*1024));if(read>0)Marshal.Copy(bytes,0,buffer,read);return read;}
        catch(Exception e)when(e is not OutOfMemoryException){failed=true;return -1;}
        finally{ArrayPool<byte>.Shared.Return(bytes);}
    }
    public override bool Seek(ulong offset){try{if(offset>long.MaxValue)return false;stream.Position=(long)offset;return true;}catch(Exception e)when(e is not OutOfMemoryException){failed=true;return false;}}
    public override void Close(){}
}
