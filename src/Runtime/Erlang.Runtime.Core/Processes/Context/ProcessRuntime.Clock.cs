using System.Numerics;

namespace Erlang;

public sealed partial class ProcessRuntime
{
    internal ErlangClockState Clock { get; }

    internal Term FinalizeTimeOffset(ProcessContext context)
    {
        lock (gate)
        {
            RequireAlive(context.Self);
            string previous = Clock.Status;
            if (previous == ErlangClockNames.Preliminary)
            {
                Clock.FinalizeSingleOffset();
                NotifyClockMonitors();
            }

            return Term.A(previous);
        }
    }

    internal void CorrectTimeOffset(BigInteger sample)
    {
        lock (gate)
        {
            if (!disposed && !IsHaltRequested && Clock.CorrectMultiOffset(sample))
                NotifyClockMonitors();
        }
    }

    private void NotifyClockMonitors()
    {
        Term current = Clock.Clock(ErlangClockNames.TimeOffset, []);
        foreach (var (reference, entry) in monitors)
        {
            if (entry.Source != ProcessMonitorSource.TimeOffset || !processes.TryGetValue(entry.Observer, out var observer))
                continue;
            // A CHANGE is nonterminal. Keep the monitor, its tag custody and any alias alive.
            SendMonitorPayload641(
                observer,
                Term.Tuple(
                    entry.Tag,
                    reference,
                    Term.A(ProcessMonitorKinds.TimeOffset),
                    entry.ReportedTarget,
                    current
                ),
                () => entry.Priority,
                entry.Custody641,
                from: Term.A(ProcessTraceNames.System)
            );
        }
    }
}
