namespace Erlang;

internal sealed unsafe partial class CountersArray
{
    private readonly object allocationWindowGate434 = new();
    private bool allocationWindowLive434 = true;
    internal NativeBlockCarrier? Carrier434 => carrier;
    internal int CarrierOffset434 => carrierOffset;

    internal bool IsAllocated434
    {
        get
        {
            lock (allocationWindowGate434) return allocationWindowLive434;
        }
    }

    private void ReleaseNativeWindow434(void* pointer)
    {
        lock (allocationWindowGate434)
        {
            NativeBlockPool.Free((nint)pointer, AllocatedBytes, carrier);
            allocationWindowLive434 = false;
        }
    }
}
