namespace Erlang;

public sealed partial class ProcessRuntime
{
    internal ValueTask<RuntimeNormalBarrierRequest> AcquireNormalBarrier696(ProcessContext requester)
        => actorDispatcher.AcquireNormalBarrier696(requester);
}
