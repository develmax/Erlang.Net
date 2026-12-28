namespace Erlang;

internal sealed partial class RuntimeAtomicsOwner
{
    internal AllocatorBlockWindow[] CaptureWindow434()
    {
        AtomicsArray[] published;
        lock (gate) published = arrays.Keys.ToArray();

        return published.Where(array => array.IsAllocated434).Select(array => new AllocatorBlockWindow(
            AllocatorBackendNames.Standard,
            AllocatorGatherNames.AtomicsType,
            Term.A(AllocatorGatherNames.System),
            array.AllocatedBytes,
            array.Carrier434,
            array.CarrierOffset434
        )).ToArray();
    }
}
