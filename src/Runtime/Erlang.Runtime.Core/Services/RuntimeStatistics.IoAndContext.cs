using System.Numerics;

namespace Erlang;

internal sealed partial class RuntimeStatistics
{
    private readonly object ioAndContextGate = new();
    private readonly Dictionary<int, (BigInteger Input, BigInteger Output)> ioBytes = new();
    private BigInteger selectedProcessDispatches;

    internal void RecordInputBytes(int identity, long count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count == 0)
            return;

        lock (ioAndContextGate)
        {
            var previous = ioBytes.GetValueOrDefault(identity);
            ioBytes[identity] = (previous.Input + count, previous.Output);
        }
    }

    internal void RecordOutputBytes(int identity, long count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count == 0)
            return;

        lock (ioAndContextGate)
        {
            var previous = ioBytes.GetValueOrDefault(identity);
            ioBytes[identity] = (previous.Input, previous.Output + count);
        }
    }

    internal void RecordSelectedProcessDispatch(ProcessContext owner, int lane, ref int previousLane)
    {
        lock (ioAndContextGate)
        {
            selectedProcessDispatches++;
            if (schedulingEnabled)
                RecordSchedulingUnderLock((int)owner.SchedulingPriorityLevel, lane, ref previousLane);
        }
    }

    // erl_process.c:10178 counts each selected process on all run queues.
    // Dirty execution has no normal lane or normal migration statistic.
    internal void RecordSelectedDirtyProcessDispatch(ProcessContext owner)
    {
        if (owner.ActorTaskScheduler is not { Role: RuntimeActorRole.Guest })
            return;
        lock (ioAndContextGate)
            selectedProcessDispatches++;
    }

    // io.c:4954-4960 includes non-scheduler activity exactly once, in
    // the reply from the scheduler on which the request was issued.
    internal (BigInteger Input, BigInteger Output) SampleIoParticipant(int identity, bool includeExternal)
    {
        lock (ioAndContextGate)
        {
            var sample = ioBytes.GetValueOrDefault(identity);
            if (!includeExternal) return sample;
            var external = ioBytes.GetValueOrDefault(ProcessSchedulerNames.Unbound);

            return (sample.Input + external.Input, sample.Output + external.Output);
        }
    }

    internal Term SampleContextSwitches()
    {
        lock (ioAndContextGate)
            return Term.Tuple(new Integer(selectedProcessDispatches), Term.I(0));
    }
}
