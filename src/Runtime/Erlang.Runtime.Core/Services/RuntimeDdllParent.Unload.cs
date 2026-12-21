namespace Erlang;

internal sealed partial class RuntimeDdllParent
{
    internal async ValueTask<Term> TryUnload(ProcessContext context, Term nameValue, Term optionsValue)
    {
        runtime.RequireDriverParentActor422(context);
        ErlDriverUnloadOptions options = ErlDriverUnloadOptions.Parse(optionsValue, context.Cancellation);
        ErlDriverName name = ErlDriverName.Parse(nameValue, context.Cancellation);
        while (true)
        {
            Task? pending;
            DdllParentRow? kill = null;
            Term? result = null;
            lock (gate)
            {
                runtime.RequireDriverParentActor422(context);
                ObjectDisposedException.ThrowIf(closing, this);
                pending = PendingMutation438;
                if (pending is null)
                {
                    DdllParentRow? row = Find(name);
                    if (row is null) return SoftError(DdllParentAtoms.NotLoaded);
                    if (row.Linked) return SoftError(DdllParentAtoms.Linked);
                    if (row.State == DdllParentStateKind.Permanent) return SoftError(DdllParentAtoms.Permanent);
                    var mine = row.Processes.First;
                    while (mine is not null && !(mine.Value.Kind == DdllParentReferenceKind.Loaded && mine.Value.Owner.Equals(context.Self))) mine = mine.Next;
                    if (mine is null && row.Processes.Any(entry => entry.Kind == DdllParentReferenceKind.Loaded))
                        return SoftError(DdllParentAtoms.NotLoadedByCaller);
                    if (mine is not null) row.Processes.Remove(mine);
                    bool otherUsers = row.Processes.Any(entry => entry.Kind == DdllParentReferenceKind.Loaded);
                    if (otherUsers)
                    {
                        return Ok(
                            DdllParentAtoms.PendingProcess,
                            options.Monitor == ErlDriverWait.Pending
                            ? AddMonitor(row, context.Self, DdllParentReferenceKind.AwaitingUnload) : null
                        );
                    }
                    if (row.State is DdllParentStateKind.Reloading or DdllParentStateKind.ForceReloading)
                    {
                        NotifyAll(
                            row,
                            kind => kind == DdllParentReferenceKind.AwaitingLoad,
                            DdllParentAtoms.Down,
                            Term.A(DdllParentAtoms.LoadCancelled)
                        );
                        row.ReloadPath = null;
                    }
                    bool force = options.KillPorts || row.KillPorts;
                    row.State = force && row.ActivePortCount1311 != 0 ? DdllParentStateKind.ForceUnloading : DdllParentStateKind.Unloading;
                    result = Ok(
                        DdllParentAtoms.PendingDriver,
                        options.Monitor == ErlDriverWait.None
                        ? null : AddMonitor(row, context.Self, DdllParentReferenceKind.AwaitingUnload)
                    );
                    if (force && row.ActivePortCount1311 != 0) kill = row;
                    QueueRetirement(row);
                }
            }
            if (pending is not null)
            {
                await pending.WaitAsync(context.Cancellation).ConfigureAwait(false);
                continue;
            }
            if (kill is not null) await killPorts(kill).ConfigureAwait(false);

            return result ?? throw new InvalidDataException(DriverParentWireNames.Invalid);
        }
    }

    internal async Task ProcessTerminated(Pid caller)
    {
        while (true)
        {
            Task? pending;
            var killed = new List<DdllParentRow>();
            lock (gate)
            {
                pending = PendingMutation438;
                if (pending is null)
                {
                    foreach (var row in drivers)
                    {
                        if (row.Linked || row.State == DdllParentStateKind.Permanent) continue;
                        for (var node = row.Processes.First; node is not null;)
                        {
                            var next = node.Next;
                            if (node.Value.Owner.Equals(caller)) row.Processes.Remove(node);
                            node = next;
                        }
                        if (row.Processes.Any(entry => entry.Kind == DdllParentReferenceKind.Loaded)) continue;
                        if (row.State is DdllParentStateKind.Reloading or DdllParentStateKind.ForceReloading)
                            NotifyAll(
                                row,
                                kind => kind == DdllParentReferenceKind.AwaitingLoad,
                                DdllParentAtoms.Down,
                                Term.A(DdllParentAtoms.LoadCancelled)
                            );
                        row.ReloadPath = null;
                        row.State = row.KillPorts && row.ActivePortCount1311 != 0 ? DdllParentStateKind.ForceUnloading : DdllParentStateKind.Unloading;
                        if (row.KillPorts && row.ActivePortCount1311 != 0) killed.Add(row);
                        QueueRetirement(row);
                    }
                }
            }
            if (pending is not null)
            {
                await pending.ConfigureAwait(false);
                continue;
            }
            var failures = new List<Exception>();
            foreach (var row in killed)
                try
                {
                    await killPorts(row).ConfigureAwait(false);
                }
                catch (Exception error)
                {
                    failures.Add(error);
                }
            if (failures.Count != 0) throw new AggregateException(failures);

            return;
        }
    }

    // Only final child PortStopped admission releases physical driver custody.
    internal void PortStopped(ulong driver, ulong port)
    {
        lock (gate)
        {
            if (!identities.TryGetValue(driver, out var row) || !row.Ports.Remove(port))
                throw new InvalidDataException(DriverParentWireNames.Invalid);
            row.ClosedPorts1311.Remove(port);
            QueueRetirement(row);
        }
    }

    internal DdllParentRow AcquirePortCore(ErlDriverName name, ulong port)
    {
        // Native port open invokes this under the shared runtime gate after the
        // stable-mutation wait and before child start; reference covers rollback.
        ObjectDisposedException.ThrowIf(closing, this);
        if (PendingMutation438 is not null) throw new InvalidOperationException(DriverParentWireNames.Invalid);
        var row = Find(name) ?? throw new ErlangException(ErlangErrorReasons.BadArgument);
        if (row.State is DdllParentStateKind.ForceUnloading or DdllParentStateKind.ForceReloading)
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        row.ClosedPorts1311.EnsureCapacity(checked(row.Ports.Count + 1));
        if (!row.Ports.Add(port)) throw new InvalidDataException(DriverParentWireNames.Invalid);

        return row;
    }
}
