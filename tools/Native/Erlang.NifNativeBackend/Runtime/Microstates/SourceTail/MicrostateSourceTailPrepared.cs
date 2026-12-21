using Erlang;

namespace Erlang.NifNativeBackend;

internal sealed record MicrostateSourceTailPrepared(
    ProcessContext Context,
    RuntimeActorDispatcher Dispatcher,
    RuntimeMicrostateRequest Request,
    RuntimeSchedulerAuxiliaryBatch Batch,
    RuntimeMicrostateSourceTail Tail,
    int SourceLane,
    object SourcePhysicalThread
);
