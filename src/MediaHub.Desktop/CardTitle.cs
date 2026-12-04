using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace MediaHub.Desktop;

sealed class CardTitle:Grid
{
    readonly TextBlock trimmed,full;
    readonly TranslateTransform offset=new();
    readonly double naturalWidth;
    CancellationTokenSource? run;
    public double Offset=>offset.X;
    public double Overflow=>Math.Max(0,naturalWidth-Bounds.Width);
    public CardTitle(string text)
    {
        Height=24;ClipToBounds=true;IsHitTestVisible=false;
        trimmed=Ui.Text(text,"title");trimmed.TextWrapping=TextWrapping.NoWrap;trimmed.TextTrimming=TextTrimming.CharacterEllipsis;
        full=Ui.Text(text,"title");full.TextWrapping=TextWrapping.NoWrap;full.HorizontalAlignment=HorizontalAlignment.Left;
        full.RenderTransform=offset;full.Measure(new Size(double.PositiveInfinity,24));naturalWidth=full.DesiredSize.Width;full.Width=naturalWidth;full.IsVisible=false;
        Children.Add(trimmed);Children.Add(full);AutomationProperties.SetName(this,text);
        DetachedFromVisualTree+=(_,_)=>Stop();
    }
    public async void Start()
    {
        Stop();
        if(Motion.Reduced||Overflow<1)return;
        var cancellation=new CancellationTokenSource();run=cancellation;
        try
        {
            await Task.Delay(500,cancellation.Token);
            var distance=Overflow;
            if(distance<1)return;
            trimmed.IsVisible=false;full.IsVisible=true;offset.X=-distance;
            var animation=new Animation{Duration=TimeSpan.FromSeconds(Math.Max(1.2,distance/48)),Easing=new LinearEasing()};
            animation.Children.Add(new KeyFrame{Cue=new Cue(0),Setters={new Setter(TranslateTransform.XProperty,0d)}});
            animation.Children.Add(new KeyFrame{Cue=new Cue(1),Setters={new Setter(TranslateTransform.XProperty,-distance)}});
            await animation.RunAsync(full,cancellation.Token);
            // Hold the final words until the pointer leaves; do not loop or snap back.
        }
        catch(OperationCanceledException){ }
        finally{if(ReferenceEquals(run,cancellation))run=null;cancellation.Dispose();}
    }
    public void Stop()
    {
        run?.Cancel();run=null;offset.X=0;full.IsVisible=false;trimmed.IsVisible=true;
    }
}
