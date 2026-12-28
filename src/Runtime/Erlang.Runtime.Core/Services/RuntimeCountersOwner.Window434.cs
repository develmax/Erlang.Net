namespace Erlang;

internal sealed partial class RuntimeCountersOwner
{
    internal AllocatorBlockWindow[] CaptureWindow434()
    {
        CountersArray[] published;
        lock (gate) published = arrays.Keys.ToArray();

        return published.Where(array => array.IsAllocated434).Select(array => new AllocatorBlockWindow(
            AllocatorBackendNames.Standard,
            AllocatorGatherNames.CountersType,
            Term.A(AllocatorGatherNames.System),
            array.AllocatedBytes,
            array.Carrier434,
            array.CarrierOffset434
        )).ToArray();
    }
}
