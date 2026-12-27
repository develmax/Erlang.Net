namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    private readonly ulong initialMinimumHeap = ResourcePolicyNames.InitialHeapWords;
    private readonly ulong initialMinimumBinaryHeap = ResourcePolicyNames.InitialBinaryHeapWords;

    // Keep the original struct for unchanged processes. A single reference
    // publishes the complete replacement to process_info and the collector.
    private sealed record PolicyChange(ProcessResourcePolicy Value);
    private PolicyChange? changedPolicy;
    internal ProcessResourcePolicy? UpdatedPolicy => Volatile.Read(ref changedPolicy)?.Value;

    internal ulong MinimumHeapWords
    {
        get => UpdatedPolicy?.MinimumHeapWords ?? initialMinimumHeap;
        init => initialMinimumHeap = value;
    }

    internal ulong MinimumBinaryHeapWords
    {
        get => UpdatedPolicy?.MinimumBinaryHeapWords ?? initialMinimumBinaryHeap;
        init => initialMinimumBinaryHeap = youngBinaryLimit = oldBinaryLimit = value;
    }

    internal Integer ChangeMinimum(ProcessResourcePolicy initial, bool binary, ulong next)
    {
        lock (Gate)
        {
            ObjectDisposedException.ThrowIf(closing, this);
            var current = UpdatedPolicy ?? initial;
            ulong previous = binary ? current.MinimumBinaryHeapWords : current.MinimumHeapWords;
            var result = new Integer(previous);
            if (next != previous)
            {
                var policy = binary ? current with { MinimumBinaryHeapWords = next }
                    : current with { MinimumHeapWords = next };
                Volatile.Write(ref changedPolicy, new PolicyChange(policy));
            }

            return result;
        }
    }
}
