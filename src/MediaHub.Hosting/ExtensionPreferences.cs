using System.Text.Json;
namespace MediaHub.Hosting;

public sealed class ExtensionPreferences(string path) {
    public Dictionary<string,bool> Enabled { get; private set; } = new(StringComparer.Ordinal);
    public string? Error { get; private set; }
    bool readable=true;
    public void Load() {
        if(!File.Exists(path))return;
        try {
            if(new FileInfo(path).Length>256*1024)throw new InvalidDataException("Preferences exceed bound");
            Enabled=JsonSerializer.Deserialize<Dictionary<string,bool>>(File.ReadAllText(path))??throw new InvalidDataException("Empty preferences");
        }catch(Exception e)when(e is IOException or JsonException or InvalidDataException){Error=e.Message;readable=false;}
    }
    public void Save() {
        if(!readable)throw new InvalidOperationException("Corrupt preferences preserved; move the file aside before saving");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temp=path+".tmp";
        File.WriteAllText(temp,JsonSerializer.Serialize(Enabled,new JsonSerializerOptions { WriteIndented=true }));
        File.Move(temp,path,true);
    }
}
