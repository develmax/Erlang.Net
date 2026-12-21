namespace Erlang;

// One actually dispatched normal-lane port execution. Source port scheduling
// starts at CONTEXT_REDS/4; this backend executes one callback per queued turn
// and yields the lane at completion. Charged work goes to real VM statistics.
internal sealed class DriverPortTurn
{
    private const int FullSlicePercent = 100;
    private const int InitialSliceDivisor = 4;

    internal int Charged = ProcessSchedulingLimits.CooperativeSlice / InitialSliceDivisor;

    internal int Consume(int percent)
    {
        int slice = ProcessSchedulingLimits.CooperativeSlice;
        percent = Math.Clamp(percent, 1, FullSlicePercent);
        Charged = (int)Math.Min(slice, (long)Charged + percent * ((slice + (FullSlicePercent - 1)) / FullSlicePercent));

        return Charged < slice ? 0 : 1;
    }
}
