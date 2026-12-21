namespace Erlang;

public sealed partial class ProcessRuntime
{
    private void StartManagedCollectorsBeforeBoot413()
    {
        // The native VM starts both preloaded actors before init. A small explicit
        // bootstrap which did not select their images must not invent them.
        if (Modules.SourceOwner(ManagedCollectorNames.LiteralModule, ManagedCollectorNames.Start, 0)
                is not PreparedBeamImage literal
            || Modules.SourceOwner(ManagedCollectorNames.TraceModule, ManagedCollectorNames.Start, 0)
                is not PreparedBeamImage trace
            || !ReferenceEquals(literal.Owner, Modules) || !ReferenceEquals(trace.Owner, Modules)
            || !ManagedCollectorSource.Matches(literal, ManagedCollectorKind.Literal, this)
            || !ManagedCollectorSource.Matches(trace, ManagedCollectorKind.Trace, this))
            return;

        ProcessContext parent;
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            ThrowIfHalted();
            parent = processes[InitializationPid];
        }
        if (!TrySpawnManagedCollector413(
            parent,
            ManagedCollectorNames.LiteralModule,
            ManagedCollectorNames.Start,
            [],
            out _
        )
            || !TrySpawnManagedCollector413(
                parent,
                ManagedCollectorNames.TraceModule,
                ManagedCollectorNames.Start,
                [],
                out _
            ))
            throw new InvalidOperationException(ManagedCollectorNames.Startup);
    }
}
