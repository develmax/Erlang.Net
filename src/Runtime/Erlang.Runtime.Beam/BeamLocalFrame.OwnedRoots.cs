namespace Erlang;

internal sealed partial class BeamLocalFrame
{
    internal bool HoldsPublishedTerm(int index, Term value)
        => ownedRoots?.HoldsPublishedTerm(index, value) == true;

    // Only already-published constructor results enter this private path.
    private void CommitConstructedY(int index, Term value)
    {
        if (ownedRoots is null)
        {
            WriteRawSlot(index, BeamRegisterSlot.FromTerm(value));

            return;
        }
        try
        {
            ownedRoots.RequireConstructedCandidate(index, value);
            BeamRegisterSlot prepared = BeamRegisterSlot.FromTerm(value);
            if (frameStorage is null)
                values![index] = prepared;
            else
                frameStorage.Write(index, prepared.StoredValue);
            ownedRoots.Commit(index);
        }
        catch
        {
            ownedRoots.Rollback(index);
            throw;
        }
    }

    internal void WriteTuple(int index, IReadOnlyList<Term> children)
    {
        if (ReadSlot(index).Kind == BeamRegisterSlotKind.Handler)
            throw new InvalidDataException(BeamRegisterProtocolNames.Handler);
        try
        {
            Term value = ownedRoots?.Tuple(index, children) ?? new TupleTerm(children);
            CommitConstructedY(index, value);
        }
        catch
        {
            ownedRoots?.Rollback(index);
            throw;
        }
    }

    internal void WriteCons(int index, Term head, Term tail)
    {
        if (ReadSlot(index).Kind == BeamRegisterSlotKind.Handler)
            throw new InvalidDataException(BeamRegisterProtocolNames.Handler);
        try
        {
            Term value = ownedRoots?.Cons(index, head, tail) ?? new Cons(head, tail);
            CommitConstructedY(index, value);
        }
        catch
        {
            ownedRoots?.Rollback(index);
            throw;
        }
    }
}
