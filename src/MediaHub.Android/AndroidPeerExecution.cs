using Android.App;
using Android.App.Job;
using Android.Content;
using Android.Net.Wifi;
namespace MediaHub.Android;

static class AndroidPeerExecution {
    const int JobId=8903;
    static WifiManager.MulticastLock? multicast;
    internal static void Visibility(bool visible){
        try{
            if(visible){
                var context=global::Android.App.Application.Context;
                if(context.GetSystemService(Context.WifiService) is WifiManager wifi){multicast??=wifi.CreateMulticastLock("mediahub-discovery");multicast?.SetReferenceCounted(false);if(multicast?.IsHeld==false)multicast.Acquire();}
                Schedule();
            }else if(multicast?.IsHeld==true)multicast.Release();
        }catch(Java.Lang.SecurityException){}
        MobileRuntime.PeerVisibility(visible);
    }
    internal static void Schedule(){
        var context=global::Android.App.Application.Context;var scheduler=(JobScheduler)context.GetSystemService(Context.JobSchedulerService)!;
        if(scheduler.GetPendingJob(JobId)!=null)return;
        using var component=new ComponentName(context,Java.Lang.Class.FromType(typeof(PeerSyncJobService)));
        using var job=new JobInfo.Builder(JobId,component).SetPersisted(true)!.SetRequiredNetworkType(NetworkType.Any)!.SetPeriodic(15*60*1000)!.Build()!;scheduler.Schedule(job);
    }
}

// Opportunistic bounded exchange; the OS may defer it in Doze. Force-stop is
// respected and requires the next explicit application launch.
[Service(Name="ru.gordry.mediahub.PeerSyncJobService",Permission="android.permission.BIND_JOB_SERVICE",Exported=true)]
public sealed class PeerSyncJobService : JobService {
    CancellationTokenSource? run;
    public override bool OnStartJob(JobParameters? parameters){
        if(parameters==null)return false;var own=new CancellationTokenSource(TimeSpan.FromSeconds(25));run=own;
        _=Task.Run(async()=>{
            bool retry=false;
            try{
                var runtime=await MobileRuntime.Current;var state=await runtime.Peers.ReadAsync(own.Token);
                if(state.Success&&state.Value!.Available)foreach(var peer in state.Value.Devices.Where(d=>d.State=="trusted").Take(8)){
                    var result=await runtime.Peers.ExchangeAsync(peer.Id,own.Token);if(!result.Success)retry=true;
                }
            }catch(OperationCanceledException){retry=true;}
            catch(Exception e)when(e is not OutOfMemoryException){retry=true;try{await (await MobileRuntime.Current).Profile.RecordAsync("android.peer-job.failed",e);}catch(Exception){}}
            finally{if(ReferenceEquals(run,own)){run=null;JobFinished(parameters,retry);}own.Dispose();}
        });return true;
    }
    public override bool OnStopJob(JobParameters? parameters){var own=run;run=null;try{own?.Cancel();}catch(ObjectDisposedException){}return true;}
}
