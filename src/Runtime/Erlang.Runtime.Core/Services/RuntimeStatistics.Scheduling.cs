using Labels = Erlang.RuntimeSchedulingStatisticsNames;
using static Erlang.RuntimeStatisticsParameters;

namespace Erlang;

// OTP-29.2.1 erl_process.c erts_sched_stat_modify / erts_sched_stat_term.
// Enabled dispatches share the context-switch lock. A flag change, a window
// read and an individual dispatch each have a single publication point.
internal sealed partial class RuntimeStatistics
{
    private readonly (ulong Executed, ulong Migrated)[] schedulingWindow = new (ulong, ulong)[SchedulingSlotCount];
    private readonly (ulong Executed, ulong Migrated)[] schedulingTotals = new (ulong, ulong)[SchedulingSlotCount];
    private bool schedulingEnabled;

    internal Term ChangeSchedulingStatistics(Term action)
    {
        lock (ioAndContextGate)
        {
            switch (action)
            {
                case Atom { Name: Labels.Enable }:
                    schedulingEnabled = true;
                    break;
                case Atom { Name: Labels.Disable }:
                    schedulingEnabled = false;
                    break;
                case Atom { Name: Labels.Clear }:
                    Array.Clear(schedulingWindow);
                    Array.Clear(schedulingTotals);
                    break;
                default:
                    throw new ErlangException(ErlangErrorReasons.BadArgument);
            }
        }

        return Term.A(ErlangBooleanAtoms.True);
    }

    internal void RecordSelectedPortDispatch(int lane, ref int previousLane)
    {
        lock (ioAndContextGate)
        {
            if (schedulingEnabled)
                RecordSchedulingUnderLock(PortSchedulingSlot, lane, ref previousLane);
        }
    }

    private void RecordSchedulingUnderLock(int slot, int lane, ref int previousLane)
    {
        // Process and port identities carry the last *counted* lane. Neither
        // clear nor disabled execution changes that identity in ERTS.
        unchecked
        {
            schedulingWindow[slot].Executed++;
            schedulingTotals[slot].Executed++;
            if (previousLane != ProcessSchedulerNames.Unbound && previousLane != lane)
            {
                schedulingWindow[slot].Migrated++;
                schedulingTotals[slot].Migrated++;
            }
        }
        previousLane = lane;
    }

    internal Term ReadSchedulingStatistics(bool total)
    {
        var snapshot = new (ulong Executed, ulong Migrated)[SchedulingSlotCount];
        lock (ioAndContextGate)
        {
            (total ? schedulingTotals : schedulingWindow).CopyTo(snapshot, 0);
            if (!total)
                Array.Clear(schedulingWindow);
        }

        Term Row(string name, int slot) => Term.Tuple(
            Term.A(name),
            new Integer(snapshot[slot].Executed),
            new Integer(snapshot[slot].Migrated)
        );

        return Term.List(
            Row(Labels.Maximum, (int)ProcessSchedulingPriority.Maximum),
            Row(Labels.High, (int)ProcessSchedulingPriority.High),
            Row(Labels.Normal, (int)ProcessSchedulingPriority.Normal),
            Row(Labels.Low, (int)ProcessSchedulingPriority.Low),
            Row(Labels.Port, PortSchedulingSlot)
        );
    }
}
