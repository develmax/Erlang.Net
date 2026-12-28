namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    // Only the dictionary may hold these tuples. get/0 copies every pair.
    // Do not mint immutable graph certificates for an internal mutable cell.
    internal TupleTerm CreatePrivateDictionaryPair(Term[] children)
        => new(AllocateEncoded526(children, [EncodedMapHeader.Tuple(2)], dictionaryPair: true));

    internal static bool IsDictionaryImmediate(Term value)
        => value is Atom or Nil || value is Integer && Storage(value) is null && IsImmediateInteger559(value);

    internal bool TryChangeImmediateValue(Term pair, Term value)
    {
        lock (Gate)
        {
            if (pair is not TupleTerm || Storage(pair) is not ProcessTermSequence
                { IsPrivateDictionaryPair: true, Count: 2, AddressPublished: false } block ||
                !IsOwnedLocal(pair) || !IsDictionaryImmediate(value) || !IsDictionaryImmediate(block[1]))
                return false;
            if (!block[1].Equals(value))
                block.Slab.Cells.WriteTerms526([value], block.Offset + 1);

            return true;
        }
    }
}
