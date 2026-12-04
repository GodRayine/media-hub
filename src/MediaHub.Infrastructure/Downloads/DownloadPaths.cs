namespace MediaHub.Infrastructure.Downloads;
internal static class DownloadPaths {
    public static string Safe(string root,string relative){
        var parts=RelativeParts(relative);
        var path=Path.GetFullPath(Path.Combine(root,Path.Combine(parts)));var prefix=Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
        if(!path.StartsWith(prefix,FileSystemPaths.Comparison))throw new InvalidDataException("Download escaped root");
        CheckLinks(path);return path;
    }
    // Metainfo has no chosen destination yet. Validate its names without
    // probing an unrelated OS temp directory (which may itself be linked).
    public static string[] RelativeParts(string relative){
        if(string.IsNullOrEmpty(relative)||Path.IsPathRooted(relative))throw new InvalidDataException("Invalid download path");
        var parts=relative.Replace('\\','/').Split('/');
        foreach(var part in parts)if(part is "" or "." or ".."||part.Length>180||part.EndsWith('.')||part.EndsWith(' ')||part.Any(c=>char.IsControl(c)||"<>:\"|?*".Contains(c))||new[]{"CON","PRN","AUX","NUL","COM1","COM2","COM3","COM4","COM5","COM6","COM7","COM8","COM9","LPT1","LPT2","LPT3","LPT4","LPT5","LPT6","LPT7","LPT8","LPT9"}.Contains(part.Split('.')[0],StringComparer.OrdinalIgnoreCase))throw new InvalidDataException("Unsafe download filename");
        return parts;
    }
    public static void CheckLinks(string path){for(var at=Path.GetFullPath(path);!string.IsNullOrEmpty(at);at=Path.GetDirectoryName(at))if((Directory.Exists(at)||File.Exists(at))&&(File.GetAttributes(at)&FileAttributes.ReparsePoint)!=0)throw new IOException("Download path contains a link");}
    public static long Free(string root){CheckLinks(root);var path=Path.GetFullPath(root);return new DriveInfo(OperatingSystem.IsWindows()?Path.GetPathRoot(path)!:path).AvailableFreeSpace;}
}
