namespace Erlang;

internal sealed partial class RuntimeDriverFrontend
{
    private async ValueTask<ErlDriverHostFrame> Handle(ErlDriverHostFrame request,
        CancellationToken cancellation)
    {
        // Peer has already authenticated session, ownership IDs and the ordered
        // event prefix. A nonzero admitted prefix is valid on reverse requests.
        if (request.Kind != ErlDriverHostKind.Request)
            throw new InvalidDataException(DriverParentWireNames.Invalid);
        if (request.Operation == ErlDriverHostOperation.PrimitiveHost)
            return await primitives.Handle(request, cancellation).ConfigureAwait(false);
        if (request.Operation == ErlDriverHostOperation.SchedulePortTask)
            return await tasks.Handle(request).ConfigureAwait(false);
        if (request.Operation == ErlDriverHostOperation.DecodeExternal455)
        {
            if (request.Driver != 0 || request.Port != 0 || request.Actor != 0 || request.Command != 0
                || request.Name is not null || request.SchedulerThread || request.Data is null)
                throw new InvalidDataException(DriverParentWireNames.Invalid);
            byte[]? decoded = null;
            int status = 0;
            try
            {
                decoded = runtime.DecodeDriverExternal455(request.Data);
            }
            catch (ErlangException)
            {
                status = -1;
            }

            return request with { Kind = ErlDriverHostKind.Response, NativeResult = status, Name = null, Data = decoded };
        }
        if (request.Operation is ErlDriverHostOperation.ReserveChild455 or ErlDriverHostOperation.CommitChild455 or ErlDriverHostOperation.AbortChild455)
        {
            RequirePortRequest(request);
            if (request.Actor != 0 || request.Name is not null || request.SchedulerThread)
                throw new InvalidDataException(DriverParentWireNames.Invalid);
            var creator = new ErlDriverPortIdentity(request.Driver, request.Port);
            byte[]? childOutput = null;
            int status = 0;
            if (request.Operation == ErlDriverHostOperation.ReserveChild455)
            {
                var reserve = ErlDriverPrimitiveWire.Decode<ErlDriverChildReserve>(request.Data);
                var reservation = ports.ReserveChild455(creator, reserve, actors.Resolve(reserve.Owner));
                if (reservation is null) status = -1;
                else childOutput = ErlDriverPrimitiveWire.Encode(reservation);
            }
            else
            {
                var transition = ErlDriverPrimitiveWire.Decode<ErlDriverChildTransition>(request.Data);
                if (request.Operation == ErlDriverHostOperation.CommitChild455)
                    status = ports.CommitChild455(creator, transition) ? 0 : -1;
                else ports.AbortChild455(creator, transition);
            }

            return request with { Kind = ErlDriverHostKind.Response, NativeResult = status, Name = null, Data = childOutput };
        }
        if (request.Actor != 0 || request.Name is not null || request.SchedulerThread)
            throw new InvalidDataException(DriverParentWireNames.Invalid);
        int result = 0;
        byte[]? output = null;
        var identity = new ErlDriverPortIdentity(request.Driver, request.Port);
        switch (request.Operation)
        {
            case ErlDriverHostOperation.BeginLinkedInitialization438:
                if (request.Driver == 0 || request.Port != 0 || request.Command != 0 || request.Data is not null)
                    throw new InvalidDataException(DriverParentWireNames.Invalid);
                output = ErlDriverPrimitiveWire.Encode(drivers.BeginLinkedInitialization438(request.Driver));
                break;
            case ErlDriverHostOperation.EndLinkedInitialization438:
                {
                    if (request.Driver == 0 || request.Port != 0 || request.Command != 0)
                        throw new InvalidDataException(DriverParentWireNames.Invalid);
                    var end = ErlDriverPrimitiveWire.Decode<ErlDriverLinkedEnd>(request.Data);
                    if (end.Scope.OwnerImage != request.Driver)
                        throw new InvalidDataException(DriverParentWireNames.Invalid);
                    drivers.EndLinkedInitialization438(end.Scope, end.CleanupSucceeded);
                    break;
                }
            case ErlDriverHostOperation.RegisterLinkedEntry:
                {
                    if (request.Port != 0 || request.Command != 0) throw new InvalidDataException(DriverParentWireNames.Invalid);
                    var registration = ErlDriverPrimitiveWire.Decode<ErlDriverLinkedRegistration>(request.Data);
                    var entry = registration.Entry;
                    if (entry.OwnerImage != request.Driver) throw new InvalidDataException(DriverParentWireNames.Invalid);
                    output = ErlDriverPrimitiveWire.Encode(drivers.RegisterLinked(entry, registration.Scope));
                    break;
                }
            case ErlDriverHostOperation.RemoveLinkedEntry:
                if (request.Driver == 0 || request.Port != 0 || request.Command != 0)
                    throw new InvalidDataException(DriverParentWireNames.Invalid);
                result = drivers.RemoveLinked(request.Driver, ErlDriverPrimitiveWire.Decode<ErlDriverLinkedScope>(request.Data));
                if (result != 1) throw new InvalidDataException(DriverParentWireNames.Invalid);
                result = 0;
                break;
            case ErlDriverHostOperation.PortFailure:
                {
                    RequirePortRequest(request);
                    var failure = ErlDriverPrimitiveWire.Decode<ErlDriverFailureRequest>(request.Data);
                    result = ports.Failure(
                        identity,
                        ExternalTermFormat.Decode(failure.ReasonEtf),
                        failure.Eof,
                        failure.Unlink
                    );
                    break;
                }
            case ErlDriverHostOperation.PortBusy:
                if (request.Driver == 0 || request.Port == 0) throw new InvalidDataException(DriverParentWireNames.Invalid);
                switch (request.Command)
                {
                    case 0: ports.SetBusy(identity, ErlDriverPrimitiveWire.Decode<bool>(request.Data)); break;
                    case 1:
                        var limits = ErlDriverPrimitiveWire.Decode<ErlDriverLimitsRequest>(request.Data);
                        output = ErlDriverPrimitiveWire.Encode(ports.BusyLimits(identity, limits.Low, limits.High));
                        break;
                    case 2: result = ports.ConsumeTimeslice(identity, ErlDriverPrimitiveWire.Decode<int>(request.Data)); break;
                    default: throw new InvalidDataException(DriverParentWireNames.Invalid);
                }
                break;
            case ErlDriverHostOperation.LockDriver:
                RequirePortRequest(request);
                if (request.Data is not null) throw new InvalidDataException(DriverParentWireNames.Invalid);
                result = ports.LockDriver(identity);
                break;
            case ErlDriverHostOperation.MonitorProcess:
                {
                    RequirePortRequest(request);
                    var monitor = ErlDriverPrimitiveWire.Decode<ErlDriverMonitorRequest>(request.Data);
                    if (ExternalTermFormat.Decode(monitor.TargetIdentityEtf) is not Pid target)
                        throw new InvalidDataException(DriverParentWireNames.Invalid);
                    output = ErlDriverPrimitiveWire.Encode(monitors.Register(
                        identity,
                        monitor.Attempt,
                        monitor.TargetActor,
                        target
                    ));
                    break;
                }
            case ErlDriverHostOperation.DemonitorProcess:
                RequirePortRequest(request);
                result = monitors.Unregister(identity, ErlDriverPrimitiveWire.Decode<ulong>(request.Data));
                break;
            case ErlDriverHostOperation.PortTermOutput:
                {
                    if (request.Command != 0) throw new InvalidDataException(DriverParentWireNames.Invalid);
                    var message = ErlDriverPrimitiveWire.Decode<ErlDriverTermDelivery>(request.Data);
                    lock (gate)
                    {
                        Pid recipient = actors.Resolve(message.RecipientActor);
                        if (ExternalTermFormat.Decode(message.RecipientEtf) is not Pid wire || wire.Id != recipient.Id)
                            throw new InvalidDataException(DriverParentWireNames.Invalid);
                        Term? sender = null;
                        if (!message.UndefinedSender) sender = ports.OriginIdentity(identity);
                        else if (request.Driver != 0 || request.Port != 0) throw new InvalidDataException(DriverParentWireNames.Invalid);
                        byte[] payload = message.MessageEtf;
                        if (message.OwnBindings455 is { Length: > 0 } bindings)
                        {
                            Term restored = ErlDriverOwnTermCodec.Decode(payload, bindings,
                                binding => binding.Actor ? actors.Resolve(binding.Handle) : ports.ResolveOwnPort455(binding.Handle));
                            payload = runtime.EncodeDriverIdentity422(restored);
                        }
                        result = runtime.DeliverDriverTerm422(recipient, payload, sender);
                    }
                    break;
                }
            default: throw new InvalidDataException(DriverParentWireNames.Invalid);
        }

        return request with { Kind = ErlDriverHostKind.Response, NativeResult = result, Name = null, Data = output };
    }

    private ValueTask Event(ErlDriverHostFrame message, CancellationToken cancellation)
    {
        if (message.Kind != ErlDriverHostKind.Event || message.Driver == 0 || message.Port == 0
            || message.Actor != 0 || message.Command != 0 || message.Name is not null
            || message.SchedulerThread || message.NativeResult != 0)
            throw new InvalidDataException(DriverParentWireNames.Invalid);
        var identity = new ErlDriverPortIdentity(message.Driver, message.Port);
        switch (message.Operation)
        {
            case ErlDriverHostOperation.PortOutput:
                ports.Output(identity, ErlDriverPrimitiveWire.Decode<ErlDriverOutput>(message.Data));
                break;
            case ErlDriverHostOperation.PortClosed1311:
                {
                    var stopped = ErlDriverPrimitiveWire.Decode<ErlDriverClosed>(message.Data);
                    if (!stopped.NativeStopped) throw new InvalidDataException(DriverParentWireNames.Invalid);
                    monitors.PortStopped(identity);
                    ports.Closed1311(identity, stopped);
                    break;
                }
            case ErlDriverHostOperation.PortStopped:
                monitors.PortStopped(identity);
                ports.Stopped(identity, ErlDriverPrimitiveWire.Decode<ErlDriverStopped>(message.Data));
                break;
            default: throw new InvalidDataException(DriverParentWireNames.Invalid);
        }

        return ValueTask.CompletedTask;
    }

    private static void RequirePortRequest(ErlDriverHostFrame request)
    {
        if (request.Driver == 0 || request.Port == 0 || request.Command != 0)
            throw new InvalidDataException(DriverParentWireNames.Invalid);
    }
}
