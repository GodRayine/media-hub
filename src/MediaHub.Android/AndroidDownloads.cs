using Android.App;
using Android.App.Job;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Avalonia.Threading;
using MediaHub.Application.Contracts;
using MediaHub.Hosting;
using MediaHub.Infrastructure.Downloads;
using DownloadManager=MediaHub.Infrastructure.Downloads.DownloadManager;
using OperationCanceledException=System.OperationCanceledException;
namespace MediaHub.Android;

// Scheduling owns an execution window, not queue state. Android may defer a
// persisted network job; force-stop intentionally requires the next app launch.
static class AndroidDownloadExecution {
    const int JobId=8901;
    static readonly SemaphoreSlim gate=new(1,1);
    static readonly HashSet<Guid> windows=[];
    internal static async Task WindowAsync(Guid owner,bool active){
        if(owner==Guid.Empty)return;
        await gate.WaitAsync();try{if(active)windows.Add(owner);else windows.Remove(owner);var runtime=await MobileRuntime.Current;await runtime.Downloads.SetExecutionAllowedAsync(windows.Count>0);}finally{gate.Release();}
    }
    internal static void Schedule(){
        var context=global::Android.App.Application.Context;
        var scheduler=(JobScheduler)context.GetSystemService(Context.JobSchedulerService)!;
        using var component=new ComponentName(context,Java.Lang.Class.FromType(typeof(DownloadJobService)));
        using var job=new JobInfo.Builder(JobId,component).SetPersisted(true)!.SetRequiredNetworkType(NetworkType.Any)!.SetMinimumLatency(1000)!.SetBackoffCriteria(30000,BackoffPolicy.Exponential)!.Build()!;
        scheduler.Schedule(job);
    }
    internal static void UserStarted(){
        Schedule();if(MobileView.Active==null||!MainActivity.Foreground)return;
        var context=global::Android.App.Application.Context;
        try{using var intent=new Intent(context,typeof(DownloadForegroundService));context.StartForegroundService(intent);}
        catch(global::Java.Lang.IllegalStateException){/* OS background-start restriction: the persisted job remains. */}
    }
    internal static bool Pending(JobState state)=>state is JobState.Queued or JobState.Resolving or JobState.Downloading or JobState.Finalizing or JobState.Pausing or JobState.Cancelling or JobState.WaitingNetwork;
    internal static async Task RetryNetwork(MobileRuntime runtime,CancellationToken ct){var list=await runtime.Downloads.ListAsync(ct);if(!list.Success)return;foreach(var entry in list.Value!.Where(e=>e.Job.State==JobState.WaitingNetwork))await runtime.Downloads.ControlAsync(new(Guid.NewGuid(),entry.Job.Version),entry.Job.Id,"resume",ct);}
}

sealed class AndroidDownloads(IManagedCapabilityScope scope,DownloadManager manager):IDownloadWorkspace {
    readonly ScopedDownloads scoped=new(scope,manager);
    public ValueTask<Result<DownloadDraft>> PrepareAsync(DownloadRequest request,CancellationToken ct)=>scoped.PrepareAsync(request,ct);
    public ValueTask<Result<DownloadPlan>> PlanAsync(Guid draft,IReadOnlyList<string> files,RootRef target,CancellationToken ct)=>scoped.PlanAsync(draft,files,target,ct);
    public ValueTask<Result<DownloadPlan>> PreviewAsync(DownloadSelection selection,CancellationToken ct)=>scoped.PreviewAsync(selection,ct);
    public async ValueTask<Result<Job>> EnqueueAsync(Command command,Guid plan,string digest,CancellationToken ct){var result=await scoped.EnqueueAsync(command,plan,digest,ct);if(result.Success)AndroidDownloadExecution.UserStarted();return result;}
    public async ValueTask<Result<Job>> ControlAsync(Command command,Guid job,string action,CancellationToken ct){var result=await scoped.ControlAsync(command,job,action,ct);if(result.Success&&action=="resume")AndroidDownloadExecution.UserStarted();return result;}
    public ValueTask<Result<IReadOnlyList<DownloadEntry>>> ListAsync(CancellationToken ct)=>scoped.ListAsync(ct);
    public ValueTask<Result<DownloadLimits>> LimitsAsync(DownloadLimits? limits,CancellationToken ct)=>scoped.LimitsAsync(limits,ct);
    public IAsyncEnumerable<Job> ObserveAsync(CancellationToken ct)=>scoped.ObserveAsync(ct);
}

[Service(Name="ru.gordry.mediahub.DownloadJobService",Permission="android.permission.BIND_JOB_SERVICE",Exported=true)]
public sealed class DownloadJobService:JobService {
    CancellationTokenSource? run;
    Guid window;
    public override bool OnStartJob(JobParameters? parameters){
        if(parameters==null)return false;var own=new CancellationTokenSource(TimeSpan.FromSeconds(25));run=own;Guid ownWindow=window=Guid.NewGuid();
        _=Task.Run(async()=>{
            bool retry=true;
            try{var runtime=await MobileRuntime.Current;await AndroidDownloadExecution.WindowAsync(ownWindow,true);await AndroidDownloadExecution.RetryNetwork(runtime,own.Token);
                while(!own.IsCancellationRequested){var list=await runtime.Downloads.ListAsync(own.Token);if(list.Success&&!list.Value!.Any(e=>AndroidDownloadExecution.Pending(e.Job.State))){retry=false;break;}await Task.Delay(1000,own.Token);}
            }catch(OperationCanceledException){}catch(Exception e)when(e is not OutOfMemoryException){try{await (await MobileRuntime.Current).Profile.RecordAsync("android.download-job.failed",e);}catch(Exception){}}
            finally{await AndroidDownloadExecution.WindowAsync(ownWindow,false);if(ReferenceEquals(run,own)){run=null;window=Guid.Empty;JobFinished(parameters,retry);}own.Dispose();}
        });return true;
    }
    public override bool OnStopJob(JobParameters? parameters){var own=run;var ownWindow=window;run=null;window=Guid.Empty;try{own?.Cancel();}catch(ObjectDisposedException){} _ =AndroidDownloadExecution.WindowAsync(ownWindow,false);return true;}
}

[Service(Name="ru.gordry.mediahub.DownloadForegroundService",Exported=false,ForegroundServiceType=ForegroundService.TypeDataSync)]
public sealed class DownloadForegroundService:Service {
    const int NotificationId=8902;const string Channel="mediahub.downloads";
    CancellationTokenSource? lifetime;
    readonly Guid window=Guid.NewGuid();
    public override IBinder? OnBind(Intent? intent)=>null;
    public override StartCommandResult OnStartCommand(Intent? intent,StartCommandFlags flags,int startId){
        if(lifetime!=null)return StartCommandResult.NotSticky;
        var manager=(NotificationManager)GetSystemService(NotificationService)!;
        manager.CreateNotificationChannel(new NotificationChannel(Channel,"Загрузки медиа",NotificationImportance.Low));
        using var launch=new Intent(this,typeof(MainActivity));using var pending=PendingIntent.GetActivity(this,0,launch,PendingIntentFlags.Immutable|PendingIntentFlags.UpdateCurrent);
        var notice=new Notification.Builder(this,Channel).SetSmallIcon(global::Android.Resource.Drawable.StatSysDownload)!.SetContentTitle("Media Hub")!.SetContentText("Загрузка медиа · управление в приложении")!.SetContentIntent(pending)!.SetOngoing(true)!.Build();
        StartForeground(NotificationId,notice,ForegroundService.TypeDataSync);var own=lifetime=new CancellationTokenSource();
        _=Task.Run(async()=>{try{var runtime=await MobileRuntime.Current;await AndroidDownloadExecution.WindowAsync(window,true);await AndroidDownloadExecution.RetryNetwork(runtime,own.Token);
            while(!own.IsCancellationRequested){var list=await runtime.Downloads.ListAsync(own.Token);if(list.Success&&!list.Value!.Any(e=>e.Job.State is JobState.Queued or JobState.Resolving or JobState.Downloading or JobState.Finalizing or JobState.Pausing or JobState.Cancelling))break;await Task.Delay(1000,own.Token);}
        }catch(OperationCanceledException){}catch(Exception e)when(e is not OutOfMemoryException){try{await (await MobileRuntime.Current).Profile.RecordAsync("android.download-service.failed",e);}catch(Exception){}}
        finally{await AndroidDownloadExecution.WindowAsync(window,false);AndroidDownloadExecution.Schedule();StopSelf();}});return StartCommandResult.NotSticky;
    }
    public override void OnTimeout(int startId,ForegroundService fgsType){lifetime?.Cancel();StopSelf();}
    public override void OnDestroy(){lifetime?.Cancel();_ =AndroidDownloadExecution.WindowAsync(window,false);base.OnDestroy();}
}
