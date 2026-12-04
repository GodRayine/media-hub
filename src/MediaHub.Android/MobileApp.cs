using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using MediaHub.Desktop;
namespace MediaHub.Android;

public sealed class MobileApp : Avalonia.Application {
    public override void Initialize(){
        var context=global::Android.App.Application.Context;
        Ui.AssetDirectory=Path.Combine(context.FilesDir!.AbsolutePath,"ui");
        Directory.CreateDirectory(Ui.AssetDirectory);
        void Copy(string source,string destination){Directory.CreateDirectory(destination);foreach(var name in context.Assets!.List(source)??[]){var path=source+"/"+name;var target=Path.Combine(destination,name);if((context.Assets.List(path)??[]).Length>0)Copy(path,target);else{using var input=context.Assets.Open(path);using var output=File.Create(target);input.CopyTo(output);}}}
        Copy("ui",Ui.AssetDirectory);Copy("ui/icons-d",Path.Combine(Ui.AssetDirectory,"icons"));Copy("ui/icons-e",Path.Combine(Ui.AssetDirectory,"icons"));
        Ui.MinimumControlHeight=48;Ui.Scale=Math.Clamp(context.Resources?.Configuration?.FontScale??1,1,2);
        Motion.Reduced=!global::Android.Animation.ValueAnimator.AreAnimatorsEnabled();
        AvaloniaXamlLoader.Load(this);AppTheme.Apply(true);
    }
    public override void OnFrameworkInitializationCompleted(){
        if(ApplicationLifetime is IActivityApplicationLifetime lifetime)lifetime.MainViewFactory=()=>new MobileView();
        base.OnFrameworkInitializationCompleted();
    }
}
