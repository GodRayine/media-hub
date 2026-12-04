using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using System.Text.Json;
namespace MediaHub.Desktop;

public sealed partial class ShellWindow {
    string Profile=>options.ProfileRoot;
    void WriteRuntimeReport() {
        if(!options.Diagnostics)return;
        Directory.CreateDirectory(Profile);
        File.WriteAllText(Path.Combine(Profile,"runtime.json"),JsonSerializer.Serialize(new {
            version=LaunchOptions.Version,api=$"{MediaHub.Extensibility.ExtensionApi.Major}.{MediaHub.Extensibility.ExtensionApi.Minor}",serviceApi=$"{MediaHub.Application.Contracts.ServiceApi.Major}.{MediaHub.Application.Contracts.ServiceApi.Minor}",schema=MediaHub.Infrastructure.SqliteProfile.SchemaVersion,lifecycle=Registry.Lifecycle,extensions=Registry.Statuses,failures=Registry.Failures,
            sections=Registry.Sections.Select(s=>new{s.OwnerId,s.Contribution.Id,s.Contribution.Title}),
            navigation=Registry.Navigation.Select(n=>new{n.OwnerId,n.Contribution.SectionId,n.Contribution.Title}),
            hostReferences=typeof(ShellWindow).Assembly.GetReferencedAssemblies().Select(a=>a.Name),
            scope="Desktop Windows/Linux: local library, player, documents, HTTP/torrent/magnet queue, scoped extension packages and desktop peers. Phone integration and dependent Android qualification WIP."
        },new JsonSerializerOptions{WriteIndented=true}));
    }
    void SaveSnapshot() {
        if(Content is not Control visual||visual.Bounds.Width<=0)return;
        var folder=Path.Combine(Profile,"snapshots");Directory.CreateDirectory(folder);
        var name=(pageId.StartsWith('@')?pageId[1..]:pageId.Replace(':','-').Replace('.','-'))+(overlay!=null?"-overlay":"")+(compact?"-narrow":"-desktop")+(AppTheme.Dark?"-dark":"-light");
        using var bitmap=new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(visual.Bounds.Width),(int)Math.Ceiling(visual.Bounds.Height)),new Vector(96,96));
        bitmap.Render(visual);bitmap.Save(Path.Combine(folder,name+".png"),PngBitmapEncoderOptions.Default);WriteRuntimeReport();
        notice="Снимок интерфейса сохранён";
    }
}
