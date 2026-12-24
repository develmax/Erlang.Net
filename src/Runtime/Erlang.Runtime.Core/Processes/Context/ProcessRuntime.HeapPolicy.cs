namespace Erlang;

public sealed partial class ProcessRuntime
{
    internal static readonly PinnedHeapSizeClasses HeapClasses = new(IntPtr.Size * ProcessSpawnResourceNames.BitsPerByte);
    private readonly RuntimeResourceDefaults heapDefaults = new(HeapClasses, new(
        ResourcePolicyNames.InitialHeapWords,
        ResourcePolicyNames.InitialBinaryHeapWords,
        ProcessFullSweepNames.DefaultThreshold
    ));

    private ProcessHeapLimit maximumHeap = ProcessHeapLimit.Default;

    internal ProcessHeapLimit MaximumHeapDefault => Volatile.Read(ref maximumHeap);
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
        try
        {
            return new Integer(flag.Name == ResourcePolicyNames.MinimumHeap
                ? heapDefaults.ExchangeMinimumHeap(value).MinimumHeapWords
                : heapDefaults.ExchangeMinimumBinaryHeap(value).MinimumBinaryHeapWords);
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        }
    }
}
