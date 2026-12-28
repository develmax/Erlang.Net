namespace Erlang;

internal sealed partial class RuntimeTimers
{
    private Timer? correction;

    internal void StartClockCorrection()
    {
        if (runtime.Clock.Mode != ErlangClockNames.MultiTimeWarp)
            return;
        var interval = TimeSpan.FromSeconds(ErlangClockParameters.CorrectionIntervalSeconds);
        if (ExecutionContext.IsFlowSuppressed())
            correction = new Timer(
                CorrectClock,
                null,
                interval,
                interval
            );
        else
            using (ExecutionContext.SuppressFlow())
                correction = new Timer(
                    CorrectClock,
                    null,
                    interval,
                    interval
                );
    }

    private void CorrectClock(object? state)
    {
        lock (gate)
        {
            if (disposed || correction is null || runtime.IsHaltRequested)
                return;
            try
            {
                using var atoms = new AtomNameScope(runtime.AtomNames);
                runtime.CorrectTimeOffset(ErlangClockState.MeasureOffset());
            }
            catch (Exception error)
            {
                // Preserve failures for the same joined shutdown as the other timer callbacks.
                Track(Task.FromException(error));
                StopClockCorrection();
            }
        }
    }

    private void StopClockCorrection()
    {
        if (correction is not null)
        {
            RetireTimer(correction);
            correction = null;
        }
    }
}
