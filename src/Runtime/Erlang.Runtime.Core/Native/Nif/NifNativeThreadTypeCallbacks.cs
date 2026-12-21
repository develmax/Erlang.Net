using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Erlang;

internal static class NifNativeThreadTypeCallbacks
{
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    internal static int Read()
    {
        if (DirtyNativeThread.Owner is not null)
            return DirtyNativeThread.Kind switch
            {
                DirtyNativeKind.Cpu => NifNativeSchedulingNames.CpuThread,
                DirtyNativeKind.Io => NifNativeSchedulingNames.IoThread,
                _ => NifNativeSchedulingNames.UndefinedThread
            };

        return RuntimeActorExecutionTurn.LaneIdentity != 0 || RuntimeNormalAuxiliaryTurn.Lane536 != 0
            ? NifNativeSchedulingNames.NormalThread
            : NifNativeSchedulingNames.UndefinedThread;
    }
}
