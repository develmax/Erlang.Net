namespace Erlang;

internal sealed class ErlDriverPortTaskParent
{
    private readonly ErlDriverHostPeer peer;
    private readonly IErlDriverPortTaskParent dispatcher;

    internal ErlDriverPortTaskParent(ErlDriverHostPeer peer, IErlDriverPortTaskParent dispatcher)
    {
        this.peer = peer;
        this.dispatcher = dispatcher;
    }

    internal async ValueTask<ErlDriverHostFrame> Handle(ErlDriverHostFrame request)
    {
        if (request.Operation != ErlDriverHostOperation.SchedulePortTask || request.Actor != 0
            || request.Name is not null || request.SchedulerThread
            || !Enum.IsDefined((ErlDriverPortTaskKind)request.Command))
            throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
        ulong job = ErlDriverPrimitiveWire.Decode<ulong>(request.Data);
        if (job == 0) throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
        await dispatcher.Dispatch(
            new(request.Driver, request.Port),
            async () =>
        {
            var result = await peer.RequestAsync(
                ErlDriverHostOperation.InvokePortTask,
                request.Driver,
                request.Port,
                0,
                request.Command,
                null,
                ErlDriverPrimitiveWire.Encode(job),
                CancellationToken.None,
                schedulerThread: true
            ).ConfigureAwait(false);
            if (result.NativeResult != 0) throw new InvalidDataException(ErlDriverHostNames.InvalidFrame);
        }
        ).ConfigureAwait(false);

        return request with { Kind = ErlDriverHostKind.Response, NativeResult = 0, Name = null, Data = null };
    }
}
