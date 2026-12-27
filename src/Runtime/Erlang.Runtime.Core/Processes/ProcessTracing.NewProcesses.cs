namespace Erlang;

internal sealed partial class ProcessTracing
{
    private ProcessTraceSettings? newProcesses;

    private ProcessTraceSettings? NewProcessSettings()
    {
        if (newProcesses is { } defaults && !processes.ContainsKey(defaults.Tracer))
            newProcesses = null;

        return newProcesses;
    }

    private void ChangeNewProcesses(
        bool enable,
        ProcessTraceFlags flags,
        Pid tracer,
        bool specified
    )
    {
        if (flags == ProcessTraceFlags.None) return;
        var previous = NewProcessSettings()?.Flags ?? ProcessTraceFlags.None;
        var next = enable ? previous | flags : previous & ~flags;
        // erl_bif_trace.c supplies no implicit tracer on disable. The
        // default-trace updater replaces the tracer on both transitions.
        // A missing or retired tracer also clears any residual flags.
        newProcesses = next == ProcessTraceFlags.None || (!enable && !specified) ||
            !processes.ContainsKey(tracer) ? null : new(next, tracer);
    }

    // Caller owns the process-table gate. The first execution turn takes
    // the same gate before running any callback. Each live view gets the
    // immutable settings in effect at admission, independently of its peers.
    internal void Spawned(Pid child)
    {
        if (newProcesses is null && namedSessions425.Count == 0) return;
        try
        {
            if (NewProcessSettings() is { } defaults) settings.Add(child, defaults);
            foreach (var session in namedSessions425)
                if (session.Alive && session.Tracing.NewProcessSettings() is { } named)
                    session.Tracing.settings.Add(child, named);
        }
        catch
        {
            settings.Remove(child);
            foreach (var session in namedSessions425) session.Tracing.settings.Remove(child);
            throw;
        }
    }
}
