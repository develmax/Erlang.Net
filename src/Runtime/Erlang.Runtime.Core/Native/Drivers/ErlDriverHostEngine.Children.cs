namespace Erlang;

internal sealed partial class ErlDriverHostEngine
{
    private long childAttempt455;

    private Task WaitConstruction455(ErlDriverPortIdentity identity, ErlDriverPortTaskKind kind)
    {
        if (kind == ErlDriverPortTaskKind.Stop) return Task.CompletedTask;
        lock (gate)
        {
            // A retained async/select job may legitimately outlive the ordinary
            // row. Existing jobs.Invoke still owns delivery versus Drop/free.
            if (!ports.TryGetValue(identity.Port, out var port)) return Task.CompletedTask;
            if (port.Identity.Driver != identity.Driver) throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);

            return port.Construction455;
        }
    }

    private ErlDriverHostFrame ChildRequest455(ErlDriverHostOperation operation, ErlDriverPortIdentity creator, object value)
        => peer.RequestAsync(
            operation,
            creator.Driver,
            creator.Port,
            0,
            0,
            null,
            ErlDriverPrimitiveWire.Encode(value),
            CancellationToken.None
        ).AsTask().GetAwaiter().GetResult();

    private nint CreateChild455(
        nint creatorHandle,
        ulong actor,
        byte[] name,
        nint callerOwnedData
    )
    {
        ErlDriverPort creator;
        lock (gate)
        {
            if (closing || !ports.TryGetValue(unchecked((ulong)creatorHandle), out creator!) || creator.Closing) return new nint(-1);
        }
        ulong attempt = checked((ulong)Interlocked.Increment(ref childAttempt455));
        var response = ChildRequest455(ErlDriverHostOperation.ReserveChild455, creator.Identity, new ErlDriverChildReserve(attempt, actor, name));
        if (response.NativeResult == -1) return new nint(-1);
        if (response.NativeResult != 0) throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
        var reservation = ErlDriverPrimitiveWire.Decode<ErlDriverChildReservation>(response.Data);
        if (reservation.Attempt != attempt || reservation.Owner != actor || reservation.Port == 0 || reservation.Port > (ulong)nint.MaxValue
            || ExternalTermFormat.Decode(reservation.PortIdentityEtf) is not PortTerm identity
            || ExternalTermFormat.Decode(reservation.OwnerIdentityEtf) is not Pid owner || identity.Id != reservation.Port)
            throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
        ErlDriverPort? child = null;
        ErlDriverPortRetirement? preparedRetirement = null;
        bool registeredHold = false;
        nint result;
        try
        {
            nuint portTerm = tokens.Port(reservation.Port, identity);
            nuint connected = tokens.Actor(actor, owner);
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(closing, this);
                if (!admittedPortIds455.Add(reservation.Port)) throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
                ports.EnsureCapacity(checked(ports.Count + 1));
                termPorts.EnsureCapacity(checked(termPorts.Count + 1));
                retirement.EnsureCapacity(checked(retirement.Count + 1));
                child = new(
                    checked((nint)reservation.Port),
                    new(creator.Identity.Driver, reservation.Port),
                    0,
                    false,
                    creator.Slot455,
                    memory!,
                    layout,
                    start!,
                    portTerm,
                    connected,
                    _ => preparedRetirement?.Stop(),
                    select!.MissingReady,
                    constructing455: true
                );
                preparedRetirement = new(child, RetirePort);
                retirement.Add(preparedRetirement.Completion);
                ports.Add(reservation.Port, child);
                termPorts.Add(portTerm, child);
            }
            ErlDriverPortTurn.RegisterChild455(creatorHandle, child);
            registeredHold = true;
            result = child.NativePort;
            var committed = ChildRequest455(
                ErlDriverHostOperation.CommitChild455,
                creator.Identity,
                new ErlDriverChildTransition(attempt, reservation.Port, true)
            );
            if (committed.NativeResult == -1)
            {
                AbortChild455(
                    creator,
                    reservation,
                    child,
                    preparedRetirement is not null,
                    registeredHold
                );

                return new nint(-1);
            }
            if (committed.NativeResult != 0) throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
        }
        catch (Exception failure)
        {
            try
            {
                AbortChild455(
                    creator,
                    reservation,
                    child,
                    preparedRetirement is not null,
                    registeredHold
                );
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(failure, cleanup);
            }
            throw;
        }
        // No allocation, IPC, callback or disposal may fail after this transfer.
        child.AdoptData455(callerOwnedData);

        return result;
    }

    private void AbortChild455(
        ErlDriverPort creator,
        ErlDriverChildReservation reservation,
        ErlDriverPort? child,
        bool prepared,
        bool registeredHold
    )
    {
        List<Exception>? failures = null;
        try
        {
            var reply = ChildRequest455(
                ErlDriverHostOperation.AbortChild455,
                creator.Identity,
                new ErlDriverChildTransition(reservation.Attempt, reservation.Port, prepared)
            );
            if (reply.NativeResult != 0) throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
        }
        catch (Exception failure)
        {
            (failures ??= new()).Add(failure);
        }
        try
        {
            child?.RequestStop();
            if (!registeredHold) child?.ReleaseConstruction455();
        }
        catch (Exception failure)
        {
            (failures ??= new()).Add(failure);
        }
        if (failures is not null) throw new AggregateException(failures);
    }
}
