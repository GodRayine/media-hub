using System.Runtime.CompilerServices;
using MediaHub.Application.Contracts;
namespace MediaHub.Hosting;

// One lifetime resource per module generation, even after hundreds of adjacent
// videos. Replaced players are disposed by the host; stopping a module also
// disposes its currently visible decoder and authenticated stream.
public sealed class ScopedPlaybackOwner : IAsyncDisposable {
    static readonly ConditionalWeakTable<IManagedCapabilityScope,ScopedPlaybackOwner> owners=new();
    IAsyncDisposable? current;
    public static void Register(IManagedCapabilityScope scope,IAsyncDisposable player){var owner=owners.GetValue(scope,s=>s.Own(new ScopedPlaybackOwner()));owner.current=player;}
    public async ValueTask DisposeAsync(){var player=Interlocked.Exchange(ref current,null);if(player!=null)await player.DisposeAsync();}
}
