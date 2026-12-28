namespace Erlang;

public sealed partial class ProcessContext
{
    internal ProcessResourcePolicy HeapPolicy
        => Volatile.Read(ref termHeap506)?.UpdatedPolicy ?? initialHeapPolicy;

    // The live block still has its original capacity until collection.
    // A changed destination minimum must never inflate the source charge.
    private ulong SourceCapacity(ProcessTermHeap? arena)
        => arena?.CapacityWords is > 0 and var words ? (ulong)words : initialHeapPolicy.MinimumHeapWords;

    internal Term ChangeMinimumHeap(Atom flag, Term value)
    {
        var defaults = Runtime.HeapDefaults;
        bool binary = flag.Name == ResourcePolicyNames.MinimumBinaryHeap;
        ulong floor = binary ? defaults.MinimumBinaryHeapWords : defaults.MinimumHeapWords;
        ulong next;
        try
        {
            next = ProcessResourcePolicyParser.Minimum(ProcessRuntime.HeapClasses, floor, value);
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new ErlangException(ErlangErrorReasons.BadArgument);
        }

        return TermHeap506.ChangeMinimum(initialHeapPolicy, binary, next);
    }
}
