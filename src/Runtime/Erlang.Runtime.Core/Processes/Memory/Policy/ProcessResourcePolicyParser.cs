namespace Erlang;

internal static class ProcessResourcePolicyParser
{
    // This is a resource-option component, not a replacement full spawn parser.
    // False means the existing option parser must validate that option itself.
    internal static bool TryApplySpawnOption(
        PinnedHeapSizeClasses classes,
        ProcessResourcePolicy defaults,
        ProcessResourcePolicy current,
        Term option,
        out ProcessResourcePolicy updated
    )
    {
        updated = current;
        if (option is not TupleTerm { Items: [Atom name, var value] })
            return false;
        switch (name.Name)
        {
            case ResourcePolicyNames.MinimumHeap:
                updated = current with { MinimumHeapWords = Minimum(classes, defaults.MinimumHeapWords, value) };

                return true;
            case ResourcePolicyNames.MinimumBinaryHeap:
                updated = current with { MinimumBinaryHeapWords = Minimum(classes, defaults.MinimumBinaryHeapWords, value) };

                return true;
            case ResourcePolicyNames.FullSweepAfter:
                updated = current with { FullSweepAfter = unchecked((ushort)classes.NonnegativeSmall(value)) };

                return true;
            default:
                return false;
        }
    }

    internal static ulong Minimum(PinnedHeapSizeClasses classes, ulong vmDefault, Term value)
    {
        ulong requested = classes.NonnegativeSmall(value);

        return requested < vmDefault ? vmDefault : classes.Next(requested);
    }

    internal static ushort SystemSweep(PinnedHeapSizeClasses classes, Term value)
    {
        ulong requested = classes.NonnegativeSmall(value);

        return requested > ushort.MaxValue ? ushort.MaxValue : (ushort)requested;
    }
}
