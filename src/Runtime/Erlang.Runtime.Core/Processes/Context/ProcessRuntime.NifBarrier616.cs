namespace Erlang;

public sealed partial class ProcessRuntime
{
    internal NifActorAdmission<RuntimeNormalBarrierRequest> AcquireNifBarrier616(ProcessContext requester)
        => actorDispatcher.AcquireNifBarrier616(requester);
}
