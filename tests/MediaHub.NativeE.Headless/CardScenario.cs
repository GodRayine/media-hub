using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Threading;
using MediaHub.NativeE;

static class CardScenario
{
    static void Pump(int milliseconds)
    {
        using var stop=new CancellationTokenSource();DispatcherTimer.RunOnce(stop.Cancel,TimeSpan.FromMilliseconds(milliseconds));
        Dispatcher.UIThread.MainLoop(stop.Token);Dispatcher.UIThread.RunJobs();
    }
    static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException(message);}
    public static int Run(string output)
    {
        var title=new CardTitle("Весенняя экспедиция — возвращение в горную долину с комментариями авторов"){Width=160};
        var window=new Window{Width=900,Height=620,Content=title};var samples=new List<object>();
        try
        {
            Motion.Reduced=false;window.Show();Pump(100);Require(title.Overflow>0,"Long title must overflow its viewport.");
            title.Start();Pump(850);samples.Add(new{step="moving",title.Offset,title.Overflow});
            Require(title.Offset<0&&title.Offset>-title.Overflow,"Long title must pan continuously within its overflow.");
            title.Stop();Pump(300);Require(Math.Abs(title.Offset)<.01,"Pointer exit must reset the title.");
            title.Start();Pump(650);title.Stop();title.Start();Pump(650);
            Require(title.Offset<0,"Re-enter must start a fresh run.");
            window.Content=null;Pump(200);Require(Math.Abs(title.Offset)<.01,"Detach must cancel stale movement.");
            var shortTitle=new CardTitle("Sintel"){Width=160};window.Content=shortTitle;Pump(50);shortTitle.Start();Pump(600);
            Require(shortTitle.Overflow==0&&shortTitle.Offset==0,"Short title must not move.");
            Motion.Reduced=true;window.Content=title;Pump(50);title.Start();Pump(650);
            Require(title.Offset==0,"Reduced motion must keep ellipsis at its origin.");
            File.WriteAllText(Path.Combine(output,"card-scenario.json"),JsonSerializer.Serialize(new{scenario="T02",passed=true,executionCount=1,criteria=7,samples,scope="Isolated marquee overflow/cancel/re-entry/detach/reduced behavior; not native visual evaluation."},new JsonSerializerOptions{WriteIndented=true}));
            Console.WriteLine("PASS T02:1 scenario/1 execution, overflow and cancellation.");return 0;
        }
        catch(Exception e){File.WriteAllText(Path.Combine(output,"card-scenario.json"),JsonSerializer.Serialize(new{scenario="T02",passed=false,error=e.ToString(),samples},new JsonSerializerOptions{WriteIndented=true}));Console.Error.WriteLine(e);return 1;}
        finally{window.Close();Motion.Reduced=false;Dispatcher.UIThread.RunJobs();}
    }
}
