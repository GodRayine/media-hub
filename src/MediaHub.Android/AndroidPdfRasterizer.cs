using Android.Graphics;
using Android.Graphics.Pdf;
using Android.OS;
using MediaHub.Application.Contracts;
using MediaHub.Infrastructure;
namespace MediaHub.Android;

static class AndroidPdfRasterizer {
    // Called only with a hash-verified immutable private revision, never a SAF
    // URI supplied to an extension. The service runs this off the UI thread.
    internal static Task<ReaderRaster> RenderAsync(string path,int section,int width,int height,string? password,CancellationToken ct)=>Task.Run(()=>{
        ct.ThrowIfCancellationRequested();
        using var file=new Java.IO.File(path);
        using var descriptor=ParcelFileDescriptor.Open(file,ParcelFileMode.ReadOnly)??throw new IOException("PDF descriptor unavailable");
        using var renderer=Open(descriptor,password);
        using var page=renderer.OpenPage(section)??throw new InvalidDataException("PDF page unavailable");
        using var bitmap=Bitmap.CreateBitmap(width,height,Bitmap.Config.Argb8888!)??throw new IOException("PDF raster unavailable");
        bitmap.EraseColor(Color.White);page.Render(bitmap,null,null,PdfRenderMode.ForDisplay);ct.ThrowIfCancellationRequested();
        var pixels=new int[width*height];bitmap.GetPixels(pixels,0,width,0,0,width,height);var bytes=new byte[pixels.Length*4];
        for(int i=0;i<pixels.Length;i++){bytes[4*i]=(byte)pixels[i];bytes[4*i+1]=(byte)(pixels[i]>>8);bytes[4*i+2]=(byte)(pixels[i]>>16);bytes[4*i+3]=(byte)(pixels[i]>>24);}
        return new ReaderRaster(width,height,bytes);
    },ct);
    static PdfRenderer Open(ParcelFileDescriptor file,string? password){
        if(password==null)return new(file);
        if(OperatingSystem.IsAndroidVersionAtLeast(35)){
            using var builder=new LoadParams.Builder();using var parameters=builder.SetPassword(password)!.Build()!;return new(file,parameters);
        }
        throw new DocumentRasterizationException(new("unsupported-platform","Защищённые PDF требуют Android15 или новее. Откройте документ на ПК либо обновите Android; исходник сохранён.",false));
    }
}
