using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Styling;

namespace MediaHub.Desktop;

// One motion policy for the proposal. No polling timers or independent easing per screen.
static class Motion
{
    public static bool Reduced;
    public static TimeSpan Duration(string kind)=>TimeSpan.FromMilliseconds(Reduced?0:kind switch{"panel"=>240,"exit"=>110,"feedback"=>100,_=>180});
    sealed class Run { public CancellationTokenSource? Cancellation; }
    static readonly ConditionalWeakTable<Control,Run> runs=new();
    static Run State(Control control)=>runs.GetValue(control,c=>{
        var state=new Run();c.DetachedFromVisualTree+=(_,_)=>state.Cancellation?.Cancel();return state;
    });
    public static void Enter(Control control)
    {
        if(Reduced){control.Opacity=1;return;}
        Fade(control,.65,1,"enter");
    }
    public static void Show(Control control)
    {
        var from=control.IsVisible?control.Opacity:0;
        control.IsVisible=true;control.IsHitTestVisible=true;
        Fade(control,from,1,"enter");
    }
    public static void Hide(Control control,Action completed)
    {
        control.IsHitTestVisible=false;
        Fade(control,control.Opacity,0,"exit",()=>{control.IsVisible=false;completed();});
    }
    static async void Fade(Control control,double from,double to,string kind,Action? completed=null)
    {
        var state=State(control);state.Cancellation?.Cancel();
        var cancellation=new CancellationTokenSource();state.Cancellation=cancellation;
        control.Opacity=to;
        try
        {
            if(!Reduced)
            {
                var animation=new Animation{Duration=Duration(kind),Easing=new CubicEaseOut()};
                animation.Children.Add(new KeyFrame{Cue=new Cue(0),Setters={new Setter(Visual.OpacityProperty,from)}});
                animation.Children.Add(new KeyFrame{Cue=new Cue(1),Setters={new Setter(Visual.OpacityProperty,to)}});
                await animation.RunAsync(control,cancellation.Token);
            }
            if(!cancellation.IsCancellationRequested)completed?.Invoke();
        }
        catch(OperationCanceledException){/* A newer state or detached page owns the result. */}
        finally{if(ReferenceEquals(state.Cancellation,cancellation))state.Cancellation=null;cancellation.Dispose();}
    }
    public static void HoverRegion(Control control)
    {
        if(Reduced)return;
        control.Transitions=new Transitions{
            new DoubleTransition{Property=Visual.OpacityProperty,Duration=Duration("feedback"),Easing=new CubicEaseOut()}};
    }
}

// Animatable properties on an attached visual use Avalonia's interruption-aware clock.
// Only these three layout widths are animated; contents stay clipped to their columns.
sealed class ShellGrid:Grid
{
    public static readonly StyledProperty<double> RailProperty=AvaloniaProperty.Register<ShellGrid,double>("Rail",84);
    public static readonly StyledProperty<double> FoldersProperty=AvaloniaProperty.Register<ShellGrid,double>("Folders",200);
    public static readonly StyledProperty<double> DetailsProperty=AvaloniaProperty.Register<ShellGrid,double>("Details",312);
    public ShellGrid(){ColumnDefinitions=new ColumnDefinitions("84,200,*,312");ClipToBounds=true;}
    Transitions PanelTransitions()=>new(){
        new DoubleTransition{Property=RailProperty,Duration=Motion.Duration("panel"),Easing=new CubicEaseOut()},
        new DoubleTransition{Property=FoldersProperty,Duration=Motion.Duration("panel"),Easing=new CubicEaseOut()},
        new DoubleTransition{Property=DetailsProperty,Duration=Motion.Duration("panel"),Easing=new CubicEaseOut()}};
    public void SetPanels(double rail,double folders,double details,bool animate)
    {
        if(!animate||Motion.Reduced)Transitions=null;
        else Transitions??=PanelTransitions();
        SetValue(RailProperty,rail);SetValue(FoldersProperty,folders);SetValue(DetailsProperty,details);
        if(!Motion.Reduced)Transitions??=PanelTransitions();
        ApplyWidths();
    }
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if(change.Property==RailProperty||change.Property==FoldersProperty||change.Property==DetailsProperty)ApplyWidths();
    }
    void ApplyWidths()
    {
        if(ColumnDefinitions.Count<4)return;
        ColumnDefinitions[0].Width=new GridLength(Math.Max(0,GetValue(RailProperty)));
        var folders=Math.Max(0,GetValue(FoldersProperty));ColumnDefinitions[1].Width=new GridLength(folders);
        ColumnDefinitions[3].Width=new GridLength(Math.Max(0,GetValue(DetailsProperty)));
        if(Children.Count>1)Children[1].IsVisible=folders>.1;
        if(Children.Count>3)Children[3].IsVisible=GetValue(DetailsProperty)>.1;
    }
}
