namespace Erlang;

// The parent supplies its actual runtime-bound implementation. This path never
// reads the dedicated child's independent environment or starts another clock.
internal sealed class ErlDriverPrimitiveParent
{
    private readonly IErlDriverPrimitiveHost host;

    internal ErlDriverPrimitiveParent(IErlDriverPrimitiveHost host) => this.host = host;

    internal ValueTask<ErlDriverHostFrame> Handle(ErlDriverHostFrame request, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (request.Operation != ErlDriverHostOperation.PrimitiveHost || request.Driver != 0
            || request.Port != 0 || request.Actor != 0 || !Enum.IsDefined((ErlDriverPrimitiveCommand)request.Command))
            throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
        int status = 0;
        byte[]? data;
        switch ((ErlDriverPrimitiveCommand)request.Command)
        {
            case ErlDriverPrimitiveCommand.GetNow:
                if (request.Name is not null || request.Data is not null)
                    throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
                data = ErlDriverPrimitiveWire.Encode(host.GetNowMicroseconds());
                break;

            case ErlDriverPrimitiveCommand.Clock:
                {
                    if (request.Name is not null) throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
                    var clock = ErlDriverPrimitiveWire.Decode<ErlDriverClockRequest>(request.Data);
                    data = ErlDriverPrimitiveWire.Encode(host.Clock(clock.Offset, clock.Unit));
                    break;
                }

            case ErlDriverPrimitiveCommand.ReadEnvironment:
                {
                    if (request.Name is null || request.Data is not null)
                        throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
                    string? value = host.ReadEnvironment(request.Name);
                    status = value is null ? -1 : 0;
                    data = value is null ? null : ErlDriverPrimitiveWire.Encode(value);
                    break;
                }

            case ErlDriverPrimitiveCommand.WriteEnvironment:
                if (request.Name is null || request.Data is null)
                    throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
                status = host.WriteEnvironment(request.Name, request.Data);
                data = null;
                break;

            default:
                throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
        }

        return ValueTask.FromResult(request with
        {
            Kind = ErlDriverHostKind.Response,
            NativeResult = status,
            Name = null,
            Data = data,
            EventSequence = 0
        });
    }
}
