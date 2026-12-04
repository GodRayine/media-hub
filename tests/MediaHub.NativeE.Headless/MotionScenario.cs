using System.Diagnostics;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using MediaHub.NativeE;

static class MotionScenario
{
    static void Pump(int milliseconds)
    {
        using var stop=new CancellationTokenSource();
        DispatcherTimer.RunOnce(stop.Cancel,TimeSpan.FromMilliseconds(milliseconds));
        Dispatcher.UIThread.MainLoop(stop.Token);
        Dispatcher.UIThread.RunJobs();
    }
    static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    public static int Run(string output)
    {
        var path=Path.Combine(output,"motion-scenario.json");var samples=new List<object>();
        var grid=new ShellGrid();var card=new Border{Width=200,Height=100};grid.Children.Add(new Border());grid.Children.Add(card);
        var window=new Window{Width=900,Height=620,Content=grid};
        try
        {
            Motion.Reduced=false;window.Show();grid.SetPanels(84,200,312,false);Pump(50);
            grid.SetPanels(52,0,32,true);Pump(55);
            var middle=grid.ColumnDefinitions[1].Width.Value;
            samples.Add(new{step="collapsing",folders=middle,property=grid.GetValue(ShellGrid.FoldersProperty),visible=grid.IsEffectivelyVisible,transitions=grid.Transitions?.Count});
            Require(middle>0&&middle<200,"Panel must interpolate rather than jump to an endpoint.");
            grid.SetPanels(84,200,312,true);
            var reversed=grid.ColumnDefinitions[1].Width.Value;
            Require(Math.Abs(reversed-middle)<8,"Reversal must start near the current visual width, without snapping.");
            Pump(340);Require(Math.Abs(grid.ColumnDefinitions[1].Width.Value-200)<.1,"Latest expansion must win.");
            var oldHideCompleted=false;Motion.Hide(card,()=>oldHideCompleted=true);Pump(30);
            var opacity=card.Opacity;Require(opacity>0&&opacity<1,"Exit should interpolate opacity.");
            Motion.Show(card);Pump(280);
            Require(card.IsVisible&&Math.Abs(card.Opacity-1)<.01&&!oldHideCompleted,"Reopen must cancel stale hide completion.");
            samples.Add(new{step="reopened",opacityBeforeReverse=opacity,visible=card.IsVisible});
            Motion.Reduced=true;grid.SetPanels(52,0,32,true);
            Require(grid.ColumnDefinitions[1].Width.Value==0,"Reduced motion must settle immediately.");
            var reducedCompleted=false;Motion.Hide(card,()=>reducedCompleted=true);
            Require(!card.IsVisible&&reducedCompleted,"Reduced exit must finish synchronously.");
            Motion.Reduced=false;Motion.Show(card);Pump(220);
            var detachedCompleted=false;Motion.Hide(card,()=>detachedCompleted=true);grid.Children.Remove(card);Pump(220);
            Require(!detachedCompleted,"Detached controls must cancel pending completion callbacks.");
            File.WriteAllText(path,JsonSerializer.Serialize(new{scenario="T01",passed=true,executionCount=1,criteria=8,samples,
                backend="Avalonia.Headless",nativeVisualAssessment=false,scope="Interrupted panel/fade state ownership and reduced motion; no native desktop input."},new JsonSerializerOptions{WriteIndented=true}));
            Console.WriteLine("PASS T01:1 scenario/1 execution; interrupted/reduced/detached state ownership.");return 0;
        }
        catch(Exception e){File.WriteAllText(path,JsonSerializer.Serialize(new{scenario="T01",passed=false,error=e.ToString(),samples},new JsonSerializerOptions{WriteIndented=true}));Console.Error.WriteLine(e);return 1;}
        finally{window.Close();Motion.Reduced=false;Dispatcher.UIThread.RunJobs();}
    }
}
