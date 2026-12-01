namespace MediaHub.Infrastructure.Downloads;
internal static class DownloadPaths {
    public static string Safe(string root,string relative){
        if(string.IsNullOrEmpty(relative)||Path.IsPathRooted(relative))throw new InvalidDataException("Invalid download path");
        var parts=relative.Replace('\\','/').Split('/');
        foreach(var part in parts)if(part is "" or "." or ".."||part.Length>180||part.EndsWith('.')||part.EndsWith(' ')||part.Any(c=>char.IsControl(c)||"<>:\"|?*".Contains(c))||new[]{"CON","PRN","AUX","NUL","COM1","COM2","COM3","COM4","COM5","COM6","COM7","COM8","COM9","LPT1","LPT2","LPT3","LPT4","LPT5","LPT6","LPT7","LPT8","LPT9"}.Contains(part.Split('.')[0],StringComparer.OrdinalIgnoreCase))throw new InvalidDataException("Unsafe download filename");
        var path=Path.GetFullPath(Path.Combine(root,Path.Combine(parts)));var prefix=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        if(!path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Download escaped root");
        CheckLinks(path);return path;
    }
    public static void CheckLinks(string path){for(var at=Path.GetFullPath(path);!string.IsNullOrEmpty(at);at=Path.GetDirectoryName(at))if((Directory.Exists(at)||File.Exists(at))&&(File.GetAttributes(at)&FileAttributes.ReparsePoint)!=0)throw new IOException("Download path contains a link");}
    public static long Free(string root){CheckLinks(root);return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(root))!).AvailableFreeSpace;}
}
