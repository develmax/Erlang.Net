namespace Erlang;

internal sealed partial class RuntimeEtsFoundation
{
    private ulong singleBlockThreshold = RuntimeEtsCarrierParameters.DefaultThreshold;

    internal void SetSingleBlockThreshold(ulong bytes)
        => Volatile.Write(ref singleBlockThreshold, bytes);
}
