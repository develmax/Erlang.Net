namespace Erlang;

internal static class ProcessSchedulingLimits
{
    // OTP 29.2.1 erl_vm.h CONTEXT_REDS sets both defaults. Keep the BIF
    // ceiling independent of local scheduling policy (bif.c, erl_process.c).
    // BUMP_REDS still clamps the charge to the unused budget.
    public const int CooperativeSlice = 4000;
    public const int NativeMaximumBump = 4000;
    public const long MaximumSmallBump = (1L << 59) - 1;
}
