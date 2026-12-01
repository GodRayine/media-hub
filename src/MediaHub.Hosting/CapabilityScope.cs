using MediaHub.Application.Contracts;
namespace MediaHub.Hosting;

public sealed class CapabilityScope : IManagedCapabilityScope {
    readonly CancellationTokenSource stopping;
    readonly Func<bool> current;
    readonly Action<Exception>? onFailure;
    readonly IReadOnlyList<Grant> grants;
    readonly object gate=new();
    readonly List<IAsyncDisposable> resources=[];
    readonly HashSet<Task> work=[];
    bool accepting=true;
    Task? disposal;
    public string ExtensionId { get; }
    public long Generation { get; }
    public CancellationToken Stopping=>stopping.Token;
    public bool IsCurrent { get {lock(gate)return accepting&&current()&&!stopping.IsCancellationRequested;} }
    public IExtensionState State { get; }
    internal CapabilityScope(string id,long generation,Func<bool> current,IExtensionState state,CancellationToken hostStopping,Action<Exception>? onFailure=null,IReadOnlyList<Grant>? grants=null){
        ExtensionId=id;Generation=generation;this.current=current;this.onFailure=onFailure;this.grants=grants?.ToArray()??[];stopping=CancellationTokenSource.CreateLinkedTokenSource(hostStopping);State=new ScopedState(this,state);
    }
    // No subsystem grants are silently enabled by a trusted-DLL UI manifest.
    public bool Allows(Grant grant)=>IsCurrent&&grants.Contains(grant);
    void Active(){if(!IsCurrent)throw new InvalidOperationException("Extension generation is no longer active");}
    public T Own<T>(T resource) where T:IAsyncDisposable {
        ArgumentNullException.ThrowIfNull(resource);lock(gate){Active();if(resources.Count>=128)throw new InvalidOperationException("Scope resource quota exceeded");resources.Add(resource);return resource;}
    }
    public Task RunAsync(Func<CancellationToken,Task> action)=>RunValueAsync(async token=>{await action(token);return true;});
    Task<T> RunValueAsync<T>(Func<CancellationToken,Task<T>> action){
        lock(gate){
            Active();
            if(work.Count>=128)throw new InvalidOperationException("Scope work quota exceeded");
            var task=Task.Run(async()=>{stopping.Token.ThrowIfCancellationRequested();return await action(stopping.Token);});
            work.Add(task);
            _=task.ContinueWith(completed=>{if(completed.Exception is {} error)onFailure?.Invoke(error.GetBaseException());lock(gate)work.Remove(completed);},CancellationToken.None,TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
            return task;
        }
    }
    internal Task BeginStoppingAsync(){lock(gate)accepting=false;return stopping.CancelAsync();}
    internal async Task DrainAsync(CancellationToken cancellation){
        Task[] tasks;lock(gate)tasks=work.ToArray();
        var all=Task.WhenAll(tasks);
        try{await all.WaitAsync(cancellation);}catch(Exception)when(all.IsCompleted&&!cancellation.IsCancellationRequested){_ = all.Exception;}
    }
    public ValueTask DisposeAsync(){lock(gate)return new(disposal??=DisposeCoreAsync());}
    async Task DisposeCoreAsync(){
        await BeginStoppingAsync();await DrainAsync(CancellationToken.None);
        List<Exception> errors=[];
        foreach(var resource in resources.AsEnumerable().Reverse())try{await resource.DisposeAsync();}catch(Exception e){errors.Add(e);}
        resources.Clear();stopping.Dispose();if(errors.Count>0)throw new AggregateException(errors);
    }
    sealed class ScopedState(CapabilityScope scope,IExtensionState state):IExtensionState {
        public async ValueTask<string?> ReadAsync(string key,CancellationToken cancellation=default)=>await scope.RunValueAsync(async stopping=>{
            using var linked=CancellationTokenSource.CreateLinkedTokenSource(stopping,cancellation);
            var result=await state.ReadAsync(key,linked.Token);scope.Active();return result;
        });
        public async ValueTask WriteAsync(string key,string json,CancellationToken cancellation=default)=>await scope.RunValueAsync(async stopping=>{
            using var linked=CancellationTokenSource.CreateLinkedTokenSource(stopping,cancellation);
            await state.WriteAsync(key,json,linked.Token);return true;
        });
    }
}

sealed class MemoryExtensionState : IExtensionState {
    readonly Dictionary<string,string> values=new(StringComparer.Ordinal);
    public ValueTask<string?> ReadAsync(string key,CancellationToken cancellation=default){cancellation.ThrowIfCancellationRequested();lock(values)return ValueTask.FromResult(values.GetValueOrDefault(key));}
    public ValueTask WriteAsync(string key,string json,CancellationToken cancellation=default){cancellation.ThrowIfCancellationRequested();lock(values)values[key]=json;return ValueTask.CompletedTask;}
}
