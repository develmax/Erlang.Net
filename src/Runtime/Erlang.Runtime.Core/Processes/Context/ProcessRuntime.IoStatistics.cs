namespace Erlang;

public sealed partial class ProcessRuntime
{
    // Attribution follows the physical thread that performs each operation.
    // A callback resumed on a pool thread uses the out-of-scheduler bucket.
    private int IoParticipant()
    {
        if (RuntimeActorExecutionTurn.IsRuntime(this))
            return RuntimeActorExecutionTurn.LaneIdentity;
        if (RuntimeNormalAuxiliaryTurn.IsRuntime536(this))
            return RuntimeNormalAuxiliaryTurn.Lane536;

        return DriverPortDispatchPermit.IoLane(this);
    }

    internal void RecordInputBytes(long count) => Statistics.RecordInputBytes(IoParticipant(), count);

    internal void RecordOutputBytes(long count) => Statistics.RecordOutputBytes(IoParticipant(), count);

    internal async ValueTask<Term> SampleIo(ProcessContext context)
    {
        using var source = await Modules.AdmitStatisticsTrap(context, ErtsInternalFunctions.GatherIoBytes, 2);
        await using var trap = new StatisticsTrapRequest(this, context, MakeReference());
        Task completion;
        try
        {
            trap.ExpectIoReplies();
            completion = actorDispatcher.GatherIoWithStatisticsTrap(context, Statistics, trap);
        }
        catch (Exception failure)
        {
            return await trap.FailAndDrain(failure);
        }

        return await trap.RunHelper(
            source,
            ErtsInternalFunctions.GatherIoBytes,
            completion,
            trap.Reference,
            Term.I(ActorDispatchCapacity)
        );
    }
}
