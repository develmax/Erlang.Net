namespace Erlang;

internal sealed partial class RuntimeActorDispatcher
{
    internal Task GatherIoWithStatisticsTrap(
        ProcessContext requester,
        RuntimeStatistics counters,
        StatisticsTrapRequest trap
    )
    {
        int own = AssignedLane420(requester);

        return ObserveStatisticsTrapNormalWorkers(
            requester,
            identity =>
            {
                var sample = counters.SampleIoParticipant(identity, identity == own);
                trap.ReplyIo(identity, new Integer(sample.Input), new Integer(sample.Output));
            },
            null,
            trap
        );
    }
}
