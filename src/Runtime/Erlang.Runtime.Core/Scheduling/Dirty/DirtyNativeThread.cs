namespace Erlang;

internal static class DirtyNativeThread
{
    [ThreadStatic] internal static ProcessContext? Owner;
    [ThreadStatic] internal static DirtyNativeKind Kind;
    [ThreadStatic] private static long reductions;

    internal static DirtyNativeKind Read(ProcessContext context) => ReferenceEquals(Owner, context) ? Kind : DirtyNativeKind.Normal;

    internal static void ChargeReductions(int count) => reductions += count;

    internal static void CommitReductions()
    {
        long completed = reductions;
        reductions = 0;
        if (completed != 0)
            Owner!.Runtime.Statistics.CommitProcessReductions(completed, dirty: true);
    }
}
