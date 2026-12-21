namespace Erlang;

internal sealed class ErlDriverHostParentProxy : IErlDriverPortHost, IErlDriverMonitorHost, IErlDriverLinkedEntryHost
{
    private readonly ErlDriverHostPeer peer;

    internal ErlDriverHostParentProxy(ErlDriverHostPeer peer) => this.peer = peer;

    private ErlDriverHostFrame Request(
        ErlDriverHostOperation operation,
        ErlDriverPortIdentity port,
        uint command = 0,
        byte[]? data = null
    )
        => peer.RequestAsync(
            operation,
            port.Driver,
            port.Port,
            0,
            command,
            null,
            data,
            CancellationToken.None
        ).AsTask().GetAwaiter().GetResult();

    public int Failure(
        ErlDriverPortIdentity port,
        Term reason,
        bool eof,
        bool unlink
    )
        => Request(
            ErlDriverHostOperation.PortFailure,
            port,
            data: ErlDriverPrimitiveWire.Encode(
            new ErlDriverFailureRequest(ExternalTermFormat.Encode(reason), eof, unlink))
        ).NativeResult;

    public void SetBusy(ErlDriverPortIdentity port, bool busy)
    {
        var result = Request(
            ErlDriverHostOperation.PortBusy,
            port,
            0,
            ErlDriverPrimitiveWire.Encode(busy)
        );
        RequireSuccess(result);
    }

    public ErlDriverBusyLimits BusyLimits(ErlDriverPortIdentity port, ulong? low, ulong? high)
    {
        var result = Request(
            ErlDriverHostOperation.PortBusy,
            port,
            1,
            ErlDriverPrimitiveWire.Encode(new ErlDriverLimitsRequest(low, high))
        );
        RequireSuccess(result);

        return ErlDriverPrimitiveWire.Decode<ErlDriverBusyLimits>(result.Data);
    }

    public int ConsumeTimeslice(ErlDriverPortIdentity port, int percent)
        => Request(
            ErlDriverHostOperation.PortBusy,
            port,
            2,
            ErlDriverPrimitiveWire.Encode(percent)
        ).NativeResult;

    public int LockDriver(ErlDriverPortIdentity port)
        => Request(ErlDriverHostOperation.LockDriver, port).NativeResult;

    public ErlDriverMonitorRegistration Register(
        ErlDriverPortIdentity port,
        ulong attempt,
        ulong targetActor,
        Pid target
    )
    {
        var result = Request(
            ErlDriverHostOperation.MonitorProcess,
            port,
            data:
            ErlDriverPrimitiveWire.Encode(new ErlDriverMonitorRequest(attempt, targetActor, ExternalTermFormat.Encode(target)))
        );
        RequireSuccess(result);

        return ErlDriverPrimitiveWire.Decode<ErlDriverMonitorRegistration>(result.Data);
    }

    public int Unregister(ErlDriverPortIdentity port, ulong attempt)
        => Request(ErlDriverHostOperation.DemonitorProcess, port,
            data: ErlDriverPrimitiveWire.Encode(attempt)).NativeResult;

    public string Session438 => peer.Session438;

    public ulong Register(ErlDriverLinkedEntryRequest entry, ErlDriverLinkedScope scope)
    {
        var result = Request(
            ErlDriverHostOperation.RegisterLinkedEntry,
            new(entry.OwnerImage, 0),
            data: ErlDriverPrimitiveWire.Encode(new ErlDriverLinkedRegistration(entry, scope))
        );
        RequireSuccess(result);

        return ErlDriverPrimitiveWire.Decode<ulong>(result.Data);
    }

    public void Remove(ulong identity, ErlDriverLinkedScope scope)
        => RequireSuccess(Request(ErlDriverHostOperation.RemoveLinkedEntry, new(identity, 0),
            data: ErlDriverPrimitiveWire.Encode(scope)));

    public ErlDriverLinkedScope BeginInitialization438(ulong ownerImage)
    {
        var result = Request(ErlDriverHostOperation.BeginLinkedInitialization438, new(ownerImage, 0));
        RequireSuccess(result);
        var scope = ErlDriverPrimitiveWire.Decode<ErlDriverLinkedScope>(result.Data);
        if (!StringComparer.Ordinal.Equals(scope.Session, peer.Session438) || scope.OwnerImage != ownerImage || scope.Token == 0)
            throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);

        return scope;
    }

    public void EndInitialization438(ErlDriverLinkedScope scope, bool cleanupSucceeded)
        => RequireSuccess(Request(
            ErlDriverHostOperation.EndLinkedInitialization438,
            new(scope.OwnerImage, 0),
            data: ErlDriverPrimitiveWire.Encode(new ErlDriverLinkedEnd(scope, cleanupSucceeded))
        ));

    private static void RequireSuccess(ErlDriverHostFrame response)
    {
        if (response.NativeResult != 0) throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
    }
}
