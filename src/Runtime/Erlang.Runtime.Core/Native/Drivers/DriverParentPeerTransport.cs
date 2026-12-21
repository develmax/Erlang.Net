namespace Erlang;

// Every scheduler=true request is admitted by the real retained auxiliary lane.
// Native finish/unload uses the source non-scheduler role. Unrelated modules do
// not gain a scheduler-thread bypass, and actor cancellation never abandons an
// already accepted child response/created native owner.
internal sealed partial class DriverParentPeerTransport
{
    private readonly ProcessRuntime runtime;
    private readonly ErlDriverHostPeer peer;
    private readonly DriverParentActorHandles actors;
    private readonly DriverDispatcherLease dispatcher;
    private Func<ErlDriverPortIdentity, Func<Task>, Task>? portDispatcher;

    internal DriverParentPeerTransport(
        ProcessRuntime runtime,
        ErlDriverHostPeer peer,
        DriverParentActorHandles actors,
        DriverDispatcherLease dispatcher
    )
    {
        this.runtime = runtime;
        this.peer = peer;
        this.actors = actors;
        this.dispatcher = dispatcher;
    }

    internal string Session438 => peer.Session438;

    internal void BindPortDispatcher(Func<ErlDriverPortIdentity, Func<Task>, Task> value)
    {
        if (Interlocked.CompareExchange(ref portDispatcher, value, null) is not null)
            throw new InvalidOperationException(DriverParentWireNames.Invalid);
    }

    private async ValueTask<ErlDriverHostFrame> Request(
        ErlDriverHostOperation operation,
        ulong driver,
        ulong port,
        ulong actor,
        uint command,
        byte[]? name,
        byte[]? data,
        CancellationToken cancellation,
        bool scheduler
    )
    {
        cancellation.ThrowIfCancellationRequested();
        ErlDriverHostFrame? response = null;
        Func<Task> invoke = async () =>
        {
            cancellation.ThrowIfCancellationRequested();
            DriverPortDispatchPermit.Require(runtime);
            response = await peer.RequestAsync(
                operation,
                driver,
                port,
                actor,
                command,
                name,
                data,
                cancellation,
                schedulerThread: scheduler
            ).ConfigureAwait(false);
        };
        if (port != 0 && scheduler)
        {
            var schedule = portDispatcher ?? throw new InvalidOperationException(DriverParentWireNames.Invalid);
            await schedule(new(driver, port), invoke).ConfigureAwait(false);
        }
        else await runtime.DispatchDriverPort422(dispatcher, invoke).ConfigureAwait(false);

        return response ?? throw new InvalidDataException(DriverParentWireNames.Invalid);
    }

    internal async ValueTask<DriverParentLoadResult> Load(
        ulong driver,
        ErlDriverName name,
        ErlDriverPath path,
        CancellationToken cancellation
    )
    {
        var reply = await Request(
            ErlDriverHostOperation.Load,
            driver,
            0,
            0,
            0,
            name.Bytes.ToArray(),
            ErlDriverPrimitiveWire.Encode(new ErlDriverLoadRequest(path.CopyBytes())),
            cancellation,
            true
        ).ConfigureAwait(false);
        if (reply.NativeResult != 0)
        {
            if (reply.Data is not null) throw new InvalidDataException(DriverParentWireNames.Invalid);

            return new(reply.NativeResult, 0);
        }
        var entry = ErlDriverPrimitiveWire.Decode<ErlDriverLoadedEntry>(reply.Data);

        return new(0, entry.Flags);
    }

    internal async ValueTask Unload(ulong driver)
    {
        var reply = await Request(
            ErlDriverHostOperation.Unload,
            driver,
            0,
            0,
            0,
            null,
            null,
            CancellationToken.None,
            false
        ).ConfigureAwait(false);
        if (reply.NativeResult != 0) throw new InvalidDataException(DriverParentWireNames.Invalid);
    }

    internal async ValueTask<ErlDriverOpenResult> Open(
        ErlDriverPortIdentity identity,
        PortTerm port,
        Pid connected,
        byte[] command,
        int flags,
        bool softEof,
        CancellationToken cancellation
    )
    {
        var request = new ErlDriverOpenRequest(
            command,
            flags,
            softEof,
            runtime.EncodeDriverIdentity422(port),
            runtime.EncodeDriverIdentity422(connected)
        );
        var reply = await Request(
            ErlDriverHostOperation.OpenPort,
            identity.Driver,
            identity.Port,
            actors.Get(connected),
            0,
            null,
            ErlDriverPrimitiveWire.Encode(request),
            cancellation,
            true
        ).ConfigureAwait(false);
        if (reply.NativeResult != 0) throw new InvalidDataException(DriverParentWireNames.Invalid);

        return ErlDriverPrimitiveWire.Decode<ErlDriverOpenResult>(reply.Data);
    }

    private ValueTask<ErlDriverHostFrame> ActorOperation(
        ErlDriverHostOperation operation,
        ErlDriverPortIdentity identity,
        Pid caller,
        uint command,
        byte[] bytes,
        CancellationToken cancellation
    )
    {
        var request = new ErlDriverActorRequest(runtime.EncodeDriverIdentity422(caller), bytes);

        return Request(
            operation,
            identity.Driver,
            identity.Port,
            actors.Get(caller),
            command,
            null,
            ErlDriverPrimitiveWire.Encode(request),
            cancellation,
            true
        );
    }

    internal async ValueTask Output(
        ErlDriverPortIdentity identity,
        Pid caller,
        byte[] bytes,
        CancellationToken cancellation
    )
    {
        var reply = await ActorOperation(
            ErlDriverHostOperation.Output,
            identity,
            caller,
            0,
            bytes,
            cancellation
        ).ConfigureAwait(false);
        if (reply.NativeResult == -1 && reply.Data is null) throw new ErlangException(ErlangErrorReasons.BadArgument);
        if (reply.NativeResult != 0) throw new InvalidDataException(DriverParentWireNames.Invalid);
    }

    internal async ValueTask<ErlDriverControlResult> Control(
        ErlDriverPortIdentity identity,
        Pid caller,
        uint command,
        byte[] bytes,
        CancellationToken cancellation
    )
    {
        var reply = await ActorOperation(
            ErlDriverHostOperation.Control,
            identity,
            caller,
            command,
            bytes,
            cancellation
        ).ConfigureAwait(false);
        if (reply.NativeResult == -1 && reply.Data is null) throw new ErlangException(ErlangErrorReasons.BadArgument);
        if (reply.NativeResult != 0) throw new InvalidDataException(DriverParentWireNames.Invalid);

        return ErlDriverPrimitiveWire.Decode<ErlDriverControlResult>(reply.Data);
    }

    internal async ValueTask<byte[]> Call(
        ErlDriverPortIdentity identity,
        Pid caller,
        uint command,
        byte[] bytes,
        CancellationToken cancellation
    )
    {
        var reply = await ActorOperation(
            ErlDriverHostOperation.Call,
            identity,
            caller,
            command,
            bytes,
            cancellation
        ).ConfigureAwait(false);
        if (reply.NativeResult == -1 && reply.Data is null) throw new ErlangException(ErlangErrorReasons.BadArgument);
        if (reply.NativeResult != 0 || reply.Data is null) throw new InvalidDataException(DriverParentWireNames.Invalid);

        return reply.Data;
    }

    internal async ValueTask SetConnected(ErlDriverPortIdentity identity, Pid connected)
    {
        var reply = await ActorOperation(
            ErlDriverHostOperation.PortConnected,
            identity,
            connected,
            0,
            [],
            CancellationToken.None
        ).ConfigureAwait(false);
        if (reply.NativeResult != 0) throw new InvalidDataException(DriverParentWireNames.Invalid);
    }

    internal async ValueTask Close(ErlDriverPortIdentity identity)
    {
        var reply = await Request(
            ErlDriverHostOperation.ClosePort,
            identity.Driver,
            identity.Port,
            0,
            0,
            null,
            null,
            CancellationToken.None,
            true
        ).ConfigureAwait(false);
        if (reply.NativeResult != 0) throw new InvalidDataException(DriverParentWireNames.Invalid);
        // Final parent removal/EXIT is driven independently by PortStopped ACK.
    }
}
