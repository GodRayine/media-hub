using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using System.Text.Json;

namespace MediaHub.Desktop;

// Typography values live in typography.json. Extensions supply meaning, never font paths.
static class Typography {
    internal sealed record TypeRole(string Family,double Size,double LineHeight,int Weight,double Tracking,string Color,int Heading=0,bool Live=false,double? MaxWidth=null,string? Features=null);
    sealed record Catalog(Dictionary<string,string> Families,Dictionary<string,string> Aliases,Dictionary<string,TypeRole> Roles);
    static readonly Lazy<Catalog> catalog=new(()=>{
        var file=Path.Combine(Ui.AssetDirectory,"typography.json");
        var value=JsonSerializer.Deserialize<Catalog>(File.ReadAllText(file),new JsonSerializerOptions{PropertyNameCaseInsensitive=true})??throw new InvalidDataException("Empty typography catalog");
        foreach(var role in value.Roles.Values)
            if(!value.Families.ContainsKey(role.Family)||role.Size<12||role.LineHeight<role.Size||role.Weight is <100 or >900)throw new InvalidDataException("Invalid typography role");
        return value;
    });
    public static string Canonical(string role)=>catalog.Value.Aliases.GetValueOrDefault(role,role);
    public static TypeRole Role(string role)=>catalog.Value.Roles.TryGetValue(Canonical(role),out var found)?found:throw new InvalidDataException("Unknown text role: "+role);
    public static FontFamily Family(string role)=>new(catalog.Value.Families[Role(role).Family].Replace("avares://MediaHub.Desktop/","avares://"+typeof(Typography).Assembly.GetName().Name+"/",StringComparison.Ordinal));
    public static double Size(string role)=>Role(role).Size*Ui.Scale;
    public static TextBlock Text(string value,string role="body",double zoom=1) {
        var token=Role(role);var factor=Ui.Scale*Math.Clamp(zoom,1,2);
        var text=new TextBlock {
            Text=value,FontFamily=Family(role),FontSize=token.Size*factor,
            LineHeight=token.LineHeight*factor,FontWeight=(FontWeight)token.Weight,
            LetterSpacing=token.Tracking*factor,Foreground=AppTheme.Brush(token.Color),
            TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Top
        };
        text.Classes.Add("type-"+Canonical(role));
        if(token.Features!=null)text.FontFeatures=FontFeatureCollection.Parse(token.Features);
        if(token.MaxWidth is {} width){text.MaxWidth=width*factor;text.HorizontalAlignment=HorizontalAlignment.Left;}
        if(token.Heading>0)AutomationProperties.SetHeadingLevel(text,token.Heading);
        if(token.Live)AutomationProperties.SetLiveSetting(text,AutomationLiveSetting.Polite);
        return text;
    }
}
