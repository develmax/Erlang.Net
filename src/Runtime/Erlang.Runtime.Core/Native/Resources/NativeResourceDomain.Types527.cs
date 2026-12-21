namespace Erlang;

internal sealed partial class NativeResourceDomain
{
    private NativeResourceTypeTable? resourceTypes527;
    private bool closePrepared527;
    private int pendingLoads527;

    internal void BeginTypeLoad527()
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closing, NativeResourceLifetimeNames.Closed);
            pendingLoads527 = checked(pendingLoads527 + 1);
        }
    }

    internal void EndTypeLoad527()
    {
        lock (gate)
        {
            if (pendingLoads527 == 0) throw new InvalidOperationException(NativeResourceLifetimeNames.Unbalanced);
            pendingLoads527--;
            if (closePrepared527 && pendingLoads527 == 0 && live.Count == 0) signal.Release();
        }
    }

    internal NativeResourceTypeTable ResourceTypes527
    {
        get
        {
            lock (gate) return resourceTypes527 ??= new(runtime, this);
        }
    }

    internal NativeResourceType CreatePendingType527(string name, NifNativeResourceImage image)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closing, NativeResourceLifetimeNames.Closed);
            var type = new NativeResourceType(
                name,
                image,
                0,
                0,
                0,
                0
            );
            try
            {
                types.Add(type);
            }
            catch
            {
                type.Dispose();
                throw;
            }

            return type;
        }
    }

    internal void RetireDetachedType575(NativeResourceType type)
    {
        lock (gate)
        {
            // Serialize the ownership transfer with Join524. There must be no
            // removed-but-not-disposed gap in which shutdown reports success.
            // This runs after all table/name locks exit. Dispose only frees the
            // token and releases a pin; ReleaseCall queues no C inline here.
            if (types.Remove(type))
                type.Dispose();
        }
    }

    internal void DiscardPendingType527(NativeResourceType type)
    {
        lock (gate) types.Remove(type);
        type.Dispose();
    }
}
