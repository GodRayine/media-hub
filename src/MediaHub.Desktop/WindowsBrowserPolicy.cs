using System.Runtime.InteropServices;
using System.Runtime.Versioning;
namespace MediaHub.Desktop;

// Small public COM ABI boundary. Slots/GUIDs verified against Microsoft's
// WebView2.h 1.0.4191.47: ICoreWebView2, _2, _3, _4 and event argument interfaces.
// No private Avalonia/.NET reflection and no script host object is exposed.
[ComVisible(true),Guid("efedc989-c396-41ca-83f7-07f845a55724"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IWebDownloadHandler {[PreserveSig]int Invoke(nint sender,nint args);}
[ComVisible(true),Guid("15e1c6a3-c72a-4df3-91d7-d097fbec6bfd"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IWebPermissionHandler {[PreserveSig]int Invoke(nint sender,nint args);}
[ComVisible(true),Guid("b29c7e28-fa79-41a8-8e44-65811c76dcb2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface IWebAcceleratorHandler {[PreserveSig]int Invoke(nint sender,nint args);}
[SupportedOSPlatform("windows"),ComVisible(true),ClassInterface(ClassInterfaceType.None)]
public sealed class WindowsBrowserPolicy : IWebDownloadHandler,IWebPermissionHandler,IWebAcceleratorHandler,IDisposable {
    nint core,extended,controller;long downloadToken,permissionToken,keyToken;readonly Action<string> candidate;readonly Func<int,int,bool>? shortcut;
    [DllImport("user32.dll")]static extern short GetKeyState(int key);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int GetInt(nint self,out int value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int Add(nint self,nint handler,out long token);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int Remove(nint self,long token);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int Set(nint self,int value);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]delegate int Get(nint self,out nint value);
    static T Method<T>(nint ptr,int slot)where T:Delegate=>Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(ptr),slot*IntPtr.Size));
    public WindowsBrowserPolicy(nint core,Action<string> candidate,nint controller=0,Func<int,int,bool>? shortcut=null){
        this.candidate=candidate;this.shortcut=shortcut;Marshal.AddRef(core);this.core=core;var iid=new Guid("20d02d59-6df2-42dc-bd06-f98a694b1302");
        try{
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(core,in iid,out extended));
            var handler=Marshal.GetComInterfaceForObject(this,typeof(IWebDownloadHandler));try{Marshal.ThrowExceptionForHR(Method<Add>(extended,75)(extended,handler,out downloadToken));}finally{Marshal.Release(handler);}
            handler=Marshal.GetComInterfaceForObject(this,typeof(IWebPermissionHandler));try{Marshal.ThrowExceptionForHR(Method<Add>(core,23)(core,handler,out permissionToken));}finally{Marshal.Release(handler);}
            if(controller!=0&&shortcut!=null){Marshal.AddRef(controller);this.controller=controller;handler=Marshal.GetComInterfaceForObject(this,typeof(IWebAcceleratorHandler));try{Marshal.ThrowExceptionForHR(Method<Add>(controller,19)(controller,handler,out keyToken));}finally{Marshal.Release(handler);}}
        }catch{Dispose();throw;}
    }
    int IWebDownloadHandler.Invoke(nint sender,nint args){
        try{
            Marshal.ThrowExceptionForHR(Method<Set>(args,5)(args,1)); // Cancel before handing a candidate to UI.
            Marshal.ThrowExceptionForHR(Method<Set>(args,9)(args,1)); // Suppress native download dialog.
            Marshal.ThrowExceptionForHR(Method<Get>(args,3)(args,out var operation));
            try{Marshal.ThrowExceptionForHR(Method<Get>(operation,9)(operation,out var text));try{var address=Marshal.PtrToStringUni(text);if(address!=null)candidate(address);}finally{Marshal.FreeCoTaskMem(text);}}finally{Marshal.Release(operation);}
            return 0;
        }catch{return unchecked((int)0x80004005);}
    }
    int IWebPermissionHandler.Invoke(nint sender,nint args){try{return Method<Set>(args,7)(args,2);/* DENY */}catch{return unchecked((int)0x80004005);}}
    int IWebAcceleratorHandler.Invoke(nint sender,nint args){
        try{Marshal.ThrowExceptionForHR(Method<GetInt>(args,3)(args,out int kind));if(kind is not (0 or 2))return 0;Marshal.ThrowExceptionForHR(Method<GetInt>(args,4)(args,out int key));
            int modifiers=(GetKeyState(17)<0?1:0)|(GetKeyState(16)<0?2:0)|(GetKeyState(18)<0?4:0);if(shortcut?.Invoke(key,modifiers)==true)Marshal.ThrowExceptionForHR(Method<Set>(args,8)(args,1));return 0;
        }catch{return 0;}
    }
    public void Dispose(){
        if(controller!=0){if(keyToken!=0)Method<Remove>(controller,20)(controller,keyToken);Marshal.Release(controller);controller=0;}

        if(extended!=0){if(downloadToken!=0)Method<Remove>(extended,76)(extended,downloadToken);Marshal.Release(extended);extended=0;}
        if(core!=0){if(permissionToken!=0)Method<Remove>(core,24)(core,permissionToken);Marshal.Release(core);core=0;}
    }
}
