namespace Erlang;

public sealed partial class ProcessRuntime
{
    internal static readonly PinnedHeapSizeClasses HeapClasses = new(IntPtr.Size * ProcessSpawnResourceNames.BitsPerByte);
    private readonly RuntimeResourceDefaults heapDefaults = new(
        HeapClasses,
        new(
        ResourcePolicyNames.InitialHeapWords,
        ResourcePolicyNames.InitialBinaryHeapWords,
        ProcessFullSweepNames.DefaultThreshold
    )
    );

    private ProcessHeapLimit maximumHeap = ProcessHeapLimit.Default;

    internal ProcessHeapLimit MaximumHeapDefault => Volatile.Read(ref maximumHeap);
    internal ProcessResourcePolicy HeapDefaults => heapDefaults.Snapshot;

    internal Term ReadMaximumHeap() => MaximumHeapDefault.ToTerm();

    internal Term ExchangeMaximumHeap(Term value)
    {
        var parsed = ProcessHeapLimit.Parse(value);
        ProcessHeapLimit previous;
        lock (gate)
        {
            if (parsed.Size != 0 && parsed.Size < heapDefaults.Snapshot.MinimumHeapWords)
                throw new ErlangException(ErlangErrorReasons.BadArgument);
            previous = maximumHeap;
            Volatile.Write(ref maximumHeap, parsed.Resolve(previous));
        }

        return previous.ToTerm();
    }

    internal Term HeapDefault(Atom flag)
    {
        var policy = heapDefaults.Snapshot;
        ulong words = flag.Name == ResourcePolicyNames.MinimumHeap ? policy.MinimumHeapWords : policy.MinimumBinaryHeapWords;

        return Term.Tuple(flag, new Integer(words));
    }

    internal Term ChangeHeapDefault(Atom flag, Term value)
    {
        bool binary = flag.Name == ResourcePolicyNames.MinimumBinaryHeap;
        ulong next;
        try
        {
            next = HeapClasses.Next(HeapClasses.NonnegativeSmall(value));
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        }
        // Validate guest cells before entering the runtime gate. Admission
        // and child creation must see the same minimum even when a monitor
        // alias is reserved between the two checks.
        ProcessResourcePolicy previous;
        lock (gate) previous = heapDefaults.ExchangeRoundedMinimum(next, binary);

        return new Integer(binary ? previous.MinimumBinaryHeapWords : previous.MinimumHeapWords);
    }
}
