namespace Erlang;

// One actually dispatched normal-lane port execution. Source port scheduling
// starts at CONTEXT_REDS/4; this backend executes one callback per queued turn
// and yields the lane at completion. Separate port work is outside the
// process reductions counted by statistics/1 (erl_process.h:529-545).
internal sealed class DriverPortTurn
{
    private const int FullSlicePercent = 100;
    private const int InitialSliceDivisor = 4;

    internal int Charged = ProcessSchedulingLimits.CooperativeSlice / InitialSliceDivisor;

    internal DriverPortTurn(ProcessRuntime runtime, ref int previousLane)
    {
        int lane = DriverPortDispatchPermit.SelectedLane(runtime);
        runtime.Statistics.RecordSelectedPortDispatch(lane, ref previousLane);
    }

    internal int Consume(int percent)
    {
        int slice = ProcessSchedulingLimits.CooperativeSlice;
        percent = Math.Clamp(percent, 1, FullSlicePercent);
        Charged = (int)Math.Min(slice, (long)Charged + percent * ((slice + (FullSlicePercent - 1)) / FullSlicePercent));

        return Charged < slice ? 0 : 1;
    }
}
