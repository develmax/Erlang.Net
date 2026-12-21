namespace Erlang;

internal sealed class NifNativeAllocationMutation : IDisposable
{
    private readonly NifNativeAllocationOwner owner;
    private bool entered;

    internal NifNativeAllocationMutation(NifNativeAllocationOwner owner, int extra)
    {
        this.owner = owner;
        Monitor.Enter(NifNativeAllocationAddresses.Gate);
        entered = true;
        try
        {
            NifNativeAllocationAddresses.Reserve528(extra);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    internal void Add528(nint pointer) => NifNativeAllocationAddresses.Add528(pointer, owner);

    internal void Remove528(nint pointer) => NifNativeAllocationAddresses.Remove528(pointer);

    public void Dispose()
    {
        if (!entered) return;
        entered = false;
        Monitor.Exit(NifNativeAllocationAddresses.Gate);
    }
}
