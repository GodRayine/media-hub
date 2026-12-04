using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace MediaHub.Hosting;

public static class PackageAssets {
    static async Task<byte[]> Read(PackageActivation package,string relative,int maximum,CancellationToken ct){
        if(!package.Files.TryGetValue(relative,out var expected))throw new PackageException("asset-missing","Ресурс не входит в пакет.");
        string path=TrustedExtensionLoader.Contained(package.Directory,relative);PackageArchive.NoLinks(path);
        await using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);if(file.Length>maximum)throw new PackageException("asset-size","Ресурс превышает предел размера.");
        using var buffer=new MemoryStream();byte[] chunk=new byte[32768];int n;
        while((n=await file.ReadAsync(chunk,ct))>0){if(buffer.Length+n>maximum)throw new PackageException("asset-size","Ресурс превышает предел размера.");buffer.Write(chunk,0,n);}
        var bytes=buffer.ToArray();if(!Convert.ToHexString(SHA256.HashData(bytes)).Equals(expected,StringComparison.OrdinalIgnoreCase))throw new PackageException("asset-hash","Ресурс изменён после установки.");return bytes;
    }
    public static async Task<string> ScriptAsync(PackageActivation package,CancellationToken ct)=>new UTF8Encoding(false,true).GetString(await Read(package,package.Manifest.Entry,256*1024,ct));
    public static async Task<byte[]> ImageAsync(PackageActivation package,string key,CancellationToken ct){
        if(!package.Manifest.Assets.TryGetValue(key,out var relative))throw new PackageException("asset-key","Расширению недоступен этот ресурс.");
        var bytes=await Read(package,relative,2*1024*1024,ct);if(!Dimensions(bytes,out _,out _))throw new PackageException("image-size","Изображение повреждено или превышает16 миллионов пикселей.");return bytes;
    }
    public static bool Dimensions(byte[] bytes,out int width,out int height){
        width=height=0;
        if(bytes.Length>=24&&bytes.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})){uint w=BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16,4)),h=BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20,4));if(w>16384||h>16384)return false;width=(int)w;height=(int)h;}
        else if(bytes.Length>=4&&bytes[0]==255&&bytes[1]==216){
            int at=2;while(at+4<bytes.Length){if(bytes[at++]!=255)return false;byte marker=bytes[at++];if(marker is 216 or 217)continue;int len=BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(at,2));if(len<2||at+len>bytes.Length)return false;
                if(marker is 192 or 193 or 194){if(len<7)return false;height=BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(at+3,2));width=BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(at+5,2));break;}at+=len;}
        }
        return width is >0 and <=16384&&height is >0 and <=16384&&(long)width*height<=16000000;
    }
}
