namespace Erlang;

public sealed partial class ProcessRuntime
{
    private NativeResourceDomain? nativeResources524;
    internal bool HasNativeResources524 => Volatile.Read(ref nativeResources524) is not null;

    internal NativeResourceDomain NativeResources524
    {
        get
        {
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(disposed, NativeResourceLifetimeNames.Closed);

                if (nativeResources524 is null)
                {
                    // Publish the actual close owner before attempting a physical start.
                    nativeResources524 = new NativeResourceDomain(this);
                    nativeResources524.Start989();
                }

                return nativeResources524;
            }
        }
    }

    private Task CloseNativeResources524()
    {
        lock (gate)
            return nativeResources524?.BeginClose524() ?? Task.CompletedTask;
    }

    private Task DrainNativeResources524() => CloseNativeResources524();
}
