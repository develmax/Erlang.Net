namespace Erlang;

internal sealed partial class RuntimeDdllParent
{
    internal async ValueTask<Term> TryLoad(
        ProcessContext context,
        Term pathValue,
        Term nameValue,
        Term optionsValue
    )
    {
        runtime.RequireDriverParentActor422(context);
        ErlDriverLoadOptions options = ErlDriverLoadOptions.Parse(optionsValue, context.Cancellation);
        ErlDriverName name = ErlDriverName.Parse(nameValue, context.Cancellation);
        ErlDriverPath path = ErlDriverPath.Parse(pathValue, name, context.Cancellation);
        while (true)
        {
            Task? pending;
            TaskCompletionSource? transaction = null;
            DdllParentRow? created = null, kill = null;
            Term? result = null;
            lock (gate)
            {
                runtime.RequireDriverParentActor422(context);
                ObjectDisposedException.ThrowIf(closing, this);
                pending = PendingMutation438;
                if (pending is null)
                {
                    DdllParentRow? row = Find(name);
                    if (row is null)
                    {
                        if (options.Reload != ErlDriverWait.None) return SoftError(DdllParentAtoms.NotLoaded);
                        ulong identity = checked(nextIdentity + 1);
                        created = new(
                            identity,
                            name,
                            path,
                            false,
                            identity,
                            options.KillPorts
                        );
                        transaction = BeginMutation();
                        try
                        {
                            identities.Add(identity, created);
                            drivers.AddFirst(created.Node);
                        }
                        catch
                        {
                            identities.Remove(identity);
                            EndMutation(transaction);
                            throw;
                        }
                        nextIdentity = identity;
                    }
                    else if (row.Linked) return SoftError(DdllParentAtoms.Linked);
                    else if (row.State == DdllParentStateKind.Permanent) return SoftError(DdllParentAtoms.Permanent);
                    else if (row.State == DdllParentStateKind.Healthy)
                    {
                        if (options.Reload == ErlDriverWait.PendingDriver
                            && !(row.Processes.Count(entry => entry.Kind == DdllParentReferenceKind.Loaded) == 1
                                && row.Processes.Any(entry => entry.Kind == DdllParentReferenceKind.Loaded && entry.Owner.Equals(context.Self))))
                            return SoftError(DdllParentAtoms.PendingProcess);
                        if (options.Reload != ErlDriverWait.None)
                        {
                            if (row.KillPorts != options.KillPorts) return SoftError(DdllParentAtoms.Inconsistent);
                            var mine = row.Processes.First;
                            while (mine is not null && !(mine.Value.Kind == DdllParentReferenceKind.Loaded && mine.Value.Owner.Equals(context.Self))) mine = mine.Next;
                            if (mine is null) return SoftError(DdllParentAtoms.NotLoadedByCaller);
                            row.Processes.Remove(mine);
                            for (var node = row.Processes.First; node is not null; node = node.Next)
                                if (node.Value.Kind == DdllParentReferenceKind.Loaded) node.Value = node.Value with { Deferred = true };
                            row.Processes.AddFirst(new DdllParentProcessReference(context.Self, DdllParentReferenceKind.Loaded, Deferred: true));
                            row.ReloadPath = path;
                            row.ReloadKillPorts = options.KillPorts;
                            row.State = row.KillPorts ? DdllParentStateKind.ForceReloading : DdllParentStateKind.Reloading;
                            result = Ok(
                                options.Reload == ErlDriverWait.PendingDriver ? DdllParentAtoms.PendingDriver : DdllParentAtoms.PendingProcess,
                                options.Monitor == ErlDriverWait.None ? null : AddMonitor(row, context.Self, DdllParentReferenceKind.AwaitingLoad)
                            );
                            if (row.KillPorts && row.ActivePortCount1311 != 0) kill = row;
                            QueueRetirement(row);
                        }
                        else
                        {
                            if (row.Path!.Key != path.Key || row.KillPorts != options.KillPorts) return SoftError(DdllParentAtoms.Inconsistent);
                            row.Processes.AddFirst(new DdllParentProcessReference(context.Self, DdllParentReferenceKind.Loaded));

                            return Ok(DdllParentAtoms.AlreadyLoaded);
                        }
                    }
                    else if (row.State is DdllParentStateKind.Unloading or DdllParentStateKind.ForceUnloading)
                    {
                        if (options.Reload != ErlDriverWait.None) return SoftError(DdllParentAtoms.NotLoadedByCaller);
                        if (row.Path!.Key != path.Key || row.KillPorts != options.KillPorts) return SoftError(DdllParentAtoms.Inconsistent);
                        row.State = DdllParentStateKind.Healthy;
                        NotifyAll(
                            row,
                            kind => kind == DdllParentReferenceKind.AwaitingUnload,
                            DdllParentAtoms.Up,
                            Term.A(DdllParentAtoms.UnloadCancelled)
                        );
                        row.Processes.AddFirst(new DdllParentProcessReference(context.Self, DdllParentReferenceKind.Loaded));

                        return Ok(DdllParentAtoms.AlreadyLoaded);
                    }
                    else if (row.State is DdllParentStateKind.Reloading or DdllParentStateKind.ForceReloading)
                    {
                        if (options.Reload != ErlDriverWait.None) return SoftError(DdllParentAtoms.PendingReload);
                        if (row.ReloadPath!.Key != path.Key || row.ReloadKillPorts != options.KillPorts) return SoftError(DdllParentAtoms.Inconsistent);
                        row.Processes.AddFirst(new DdllParentProcessReference(context.Self, DdllParentReferenceKind.Loaded, Deferred: true));

                        return Ok(DdllParentAtoms.PendingDriver, AddMonitor(row, context.Self, DdllParentReferenceKind.AwaitingLoad));
                    }
                    else throw new InvalidDataException(DriverParentWireNames.Invalid);
                }
            }
            if (pending is not null)
            {
                await pending.WaitAsync(context.Cancellation).ConfigureAwait(false);
                continue;
            }
            if (created is not null)
            {
                DriverParentLoadResult loaded;
                try
                {
                    loaded = await transport.Load(
                        created.Identity,
                        name,
                        path,
                        context.Cancellation
                    ).ConfigureAwait(false);
                }
                catch
                {
                    lock (gate)
                    {
                        created.Node.List?.Remove(created.Node);
                        identities.Remove(created.Identity);
                        EndMutation(transaction!);
                    }
                    throw;
                }
                lock (gate)
                {
                    int error = loaded.Error;
                    if (error == 0)
                    {
                        created.NativeFlags = loaded.Flags;
                        created.State = DdllParentStateKind.Healthy;
                        if (!closing && runtime.DriverTargetAlive422(context.Self))
                            created.Processes.AddFirst(new DdllParentProcessReference(context.Self, DdllParentReferenceKind.Loaded));
                        else
                        {
                            created.State = DdllParentStateKind.Unloading;
                            QueueRetirement(created);
                        }
                    }
                    else
                    {
                        created.Node.List?.Remove(created.Node);
                        identities.Remove(created.Identity);
                    }
                    EndMutation(transaction!);
                }
                context.Cancellation.ThrowIfCancellationRequested();

                return loaded.Error == 0 ? Ok(DdllParentAtoms.Loaded)
                    : Term.Tuple(Term.A(DdllParentAtoms.Error), DdllParentLoadError.Value(loaded.Error));
            }
            if (kill is not null) await killPorts(kill).ConfigureAwait(false);

            return result ?? throw new InvalidDataException(DriverParentWireNames.Invalid);
        }
    }
}
