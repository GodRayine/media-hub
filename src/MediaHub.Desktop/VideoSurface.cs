using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using LibVLCSharp.Shared;
namespace MediaHub.Desktop;

// LibVLC supplies real decoded frames to the compositor. No child HWND obscures
// menus, controls or in-app dialogs. One reusable frame and at most one UI post.
internal sealed class VideoSurface:Image,IDisposable {
    readonly object gate=new();
    IntPtr allocation,pixels;byte[] frame=[];int width,height,pitch,pending;bool disposed;
    WriteableBitmap? bitmap;MediaPlayer? bound;
    readonly MediaPlayer.LibVLCVideoLockCb lockCallback;
    readonly MediaPlayer.LibVLCVideoUnlockCb unlockCallback;
    readonly MediaPlayer.LibVLCVideoDisplayCb displayCallback;
    readonly MediaPlayer.LibVLCVideoFormatCb formatCallback;
    readonly MediaPlayer.LibVLCVideoCleanupCb cleanupCallback;
    public VideoSurface(){
        Stretch=Stretch.Uniform;Avalonia.Automation.AutomationProperties.SetName(this,"Изображение видео");
        lockCallback=(_,planes)=>{Marshal.WriteIntPtr(planes,pixels);return IntPtr.Zero;};
        unlockCallback=(_,_,_)=>{};displayCallback=(_,_)=>Frame();formatCallback=Format;cleanupCallback=(ref IntPtr _)=>Clear();
    }
    public MediaPlayer? MediaPlayer {get=>bound;set{if(value==null||ReferenceEquals(bound,value))return;bound=value;value.SetVideoCallbacks(lockCallback,unlockCallback,displayCallback);value.SetVideoFormatCallbacks(formatCallback,cleanupCallback);}}
    uint Format(ref IntPtr opaque,IntPtr chroma,ref uint w,ref uint h,ref uint pitches,ref uint lines){
        try{lock(gate){if(disposed||w==0||h==0||w>8192||h>8192||(ulong)w*h>33554432)return 0;Clear();width=(int)w;height=(int)h;pitch=(width*4+31)&~31;int size=checked(pitch*height);allocation=Marshal.AllocHGlobal(size+31);pixels=new IntPtr((allocation.ToInt64()+31)&~31L);frame=new byte[size];w=(uint)width;h=(uint)height;pitches=(uint)pitch;lines=(uint)height;Marshal.Copy(new byte[]{82,86,51,50},0,chroma,4);return 1;}}
        catch(Exception e)when(e is not OutOfMemoryException){return 0;}
    }
    void Frame(){
        lock(gate){if(disposed||pixels==IntPtr.Zero)return;Marshal.Copy(pixels,frame,0,frame.Length);}
        if(Interlocked.Exchange(ref pending,1)!=0)return;
        Dispatcher.UIThread.Post(()=>{try{lock(gate){if(disposed||frame.Length==0)return;if(bitmap==null||bitmap.PixelSize.Width!=width||bitmap.PixelSize.Height!=height){Source=null;bitmap?.Dispose();bitmap=new(new PixelSize(width,height),new Vector(96,96),PixelFormat.Bgra8888,AlphaFormat.Opaque);Source=bitmap;}using var target=bitmap.Lock();for(int y=0;y<height;y++)Marshal.Copy(frame,y*pitch,target.Address+y*target.RowBytes,width*4);}InvalidateVisual();}finally{Interlocked.Exchange(ref pending,0);}},DispatcherPriority.Render);
    }
    void Clear(){lock(gate){if(allocation!=IntPtr.Zero)Marshal.FreeHGlobal(allocation);allocation=pixels=IntPtr.Zero;frame=[];}}
    public void Dispose(){lock(gate){disposed=true;Clear();Source=null;bitmap?.Dispose();bitmap=null;}}
}
