namespace Erlang;

internal sealed partial class ErlDriverHostEngine
{
    internal async ValueTask<ErlDriverHostFrame> Handle(ErlDriverHostFrame request, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (request.Kind != ErlDriverHostKind.Request || request.Name is not null && request.Operation != ErlDriverHostOperation.Load)
            throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
        if (IsAsyncAccounting1151(request.Operation))
            return await HandleAsyncAccounting1151(request).ConfigureAwait(false);
        byte[]? data = null;
        int result = 0;
        switch (request.Operation)
        {
            case ErlDriverHostOperation.Load:
                {
                    RequireMetadata(request, hasPort: false, hasActor: false);
                    if (request.Name is null) throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
                    lock (gate) ObjectDisposedException.ThrowIf(closing, this);
                    var loadInput = ErlDriverPrimitiveWire.Decode<ErlDriverLoadRequest>(request.Data);
                    result = await images.LoadAsync(
                        request.Driver,
                        request.Name,
                        loadInput.NativePath,
                        request.SchedulerThread
                    ).ConfigureAwait(false);
                    if (result == ErlDriverLoadErrors.NoError)
                        data = ErlDriverPrimitiveWire.Encode(new ErlDriverLoadedEntry(unchecked((uint)images.PortSlot(request.Driver).Entry.Flags)));
                    break;
                }
            case ErlDriverHostOperation.Unload:
                RequireMetadata(request, hasPort: false, hasActor: false);
                if (request.Data is not null) throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
                await images.UnloadAsync(request.Driver).ConfigureAwait(false);
                break;
            case ErlDriverHostOperation.OpenPort:
                RequireMetadata(request, hasPort: true, hasActor: true);
                if (!request.SchedulerThread) throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
                data = ErlDriverPrimitiveWire.Encode(Open(request));
                break;
            case ErlDriverHostOperation.Output:
            case ErlDriverHostOperation.Control:
            case ErlDriverHostOperation.Call:
                if (request.Driver == 0 || request.Port == 0 || request.Actor == 0 || !request.SchedulerThread)
                    throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
                if (request.Operation == ErlDriverHostOperation.Output && request.Command != 0)
                    throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
                var input = ErlDriverPrimitiveWire.Decode<ErlDriverActorRequest>(request.Data);
                if (ExternalTermFormat.Decode(input.ActorIdentityEtf) is not Pid actor)
                    throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
                nuint caller = tokens.Actor(request.Actor, actor);
                try
                {
                    var port = ResolveOrdinary(request);
                    await port.Construction455.ConfigureAwait(false);
                    switch (request.Operation)
                    {
                        case ErlDriverHostOperation.Output:
                            port.Output(input.Bytes, caller, request.SchedulerThread);
                            break;
                        case ErlDriverHostOperation.Control:
                            data = ErlDriverPrimitiveWire.Encode(port.Control(
                                request.Command,
                                input.Bytes,
                                caller,
                                request.SchedulerThread
                            ));
                            break;
                        default:
                            data = port.Call(
                                request.Command,
                                input.Bytes,
                                caller,
                                request.SchedulerThread
                            );
                            break;
                    }
                }
                catch (ErlDriverSourceBadArgument)
                {
                    result = -1;
                    data = null;
                }
                break;
            case ErlDriverHostOperation.DistributionOutput457:
                RequireMetadata(request, hasPort: true, hasActor: false);
                if (!request.SchedulerThread || request.Data is null)
                    throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
                var distributionPort = ResolveOrdinary(request);
                await distributionPort.Construction455.ConfigureAwait(false);
                distributionPort.OutputDistribution457(request.Data);
                break;
            case ErlDriverHostOperation.ClosePort:
                RequireMetadata(request, hasPort: true, hasActor: false);
                if (request.Data is not null || !request.SchedulerThread)
                    throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
                ErlDriverPort? closingPort;
                lock (gate) ports.TryGetValue(request.Port, out closingPort);
                if (closingPort is not null && closingPort.Identity.Driver != request.Driver)
                    throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
                using (new ErlDriverThreadRole(request.SchedulerThread)) closingPort?.RequestStop();
                break;
            case ErlDriverHostOperation.ProcessExited:
                RequireMetadata(request, hasPort: true, hasActor: false);
                await monitors!.ProcessExited(new(request.Driver, request.Port),
                    ErlDriverPrimitiveWire.Decode<ulong>(request.Data)).ConfigureAwait(false);
                break;
            case ErlDriverHostOperation.InvokePortTask:
                await WaitConstruction455(new(request.Driver, request.Port), (ErlDriverPortTaskKind)request.Command).ConfigureAwait(false);

                return jobs!.Invoke(request);
            case ErlDriverHostOperation.PortConnected:
                if (request.Driver == 0 || request.Port == 0 || request.Actor == 0 || request.Command != 0)
                    throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
                var connection = ErlDriverPrimitiveWire.Decode<ErlDriverActorRequest>(request.Data);
                if (connection.Bytes.Length != 0 || ExternalTermFormat.Decode(connection.ActorIdentityEtf) is not Pid connected)
                    throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
                ResolveOrdinary(request).Connected = tokens.Actor(request.Actor, connected);
                break;
            case ErlDriverHostOperation.Shutdown:
                if (request.Driver != 0 || request.Port != 0 || request.Actor != 0 || request.Command != 0
                    || request.Data is not null || request.SchedulerThread)
                    throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
                await CloseAsync().ConfigureAwait(false);
                break;
            default:
                throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
        }
        if (fault.Failure is { } failure) throw new IOException(ErlDriverHostNames.Closed, failure);

        return request with { Kind = ErlDriverHostKind.Response, NativeResult = result, Name = null, Data = data };
    }

    private static void RequireMetadata(ErlDriverHostFrame request, bool hasPort, bool hasActor)
    {
        if (request.Driver == 0 || hasPort != (request.Port != 0) || hasActor != (request.Actor != 0) || request.Command != 0)
            throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
    }

    private ErlDriverPort ResolveOrdinary(ErlDriverHostFrame request)
    {
        lock (gate)
        {
            if (!ports.TryGetValue(request.Port, out var port)) throw new ErlDriverSourceBadArgument();
            if (port.Identity.Driver != request.Driver) throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
            if (closing || port.Closing) throw new ErlDriverSourceBadArgument();

            return port;
        }
    }

    private ErlDriverOpenResult Open(ErlDriverHostFrame request)
    {
        var input = ErlDriverPrimitiveWire.Decode<ErlDriverOpenRequest>(request.Data);
        if (ExternalTermFormat.Decode(input.PortIdentityEtf) is not PortTerm identity
            || ExternalTermFormat.Decode(input.ConnectedIdentityEtf) is not Pid connected)
            throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
        var slot = linked!.PortSlot(request.Driver) ?? images.PortSlot(request.Driver);
        nuint portTerm = tokens.Port(request.Port, identity);
        nuint actor = tokens.Actor(request.Actor, connected);
        ErlDriverPort port;
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(closing, this);
            if (request.Port == 0 || request.Port > (ulong)nint.MaxValue || !admittedPortIds455.Add(request.Port))
                throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
            ErlDriverPortRetirement? preparedRetirement = null;
            port = new(
                checked((nint)request.Port),
                new(request.Driver, request.Port),
                input.OpenFlags,
                input.SoftEof,
                slot,
                memory!,
                layout,
                start!,
                portTerm,
                actor,
                _ => preparedRetirement?.Stop(),
                select!.MissingReady
            );
            try
            {
                preparedRetirement = new(port, RetirePort);
                retirement.Add(preparedRetirement.Completion);
                ports.Add(request.Port, port);
                try
                {
                    termPorts.Add(portTerm, port);
                }
                catch
                {
                    ports.Remove(request.Port);
                    throw;
                }
            }
            catch
            {
                port.Dispose();
                throw;
            }
        }
        var started = port.Start(input.CommandBytes, actor, request.SchedulerThread);

        return new(started.Failed ? checked((int)started.Data) : 0, started.NativeErrno);
    }
}
