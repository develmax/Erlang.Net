namespace Erlang;

internal sealed partial class BeamRegisterState
{
    public bool HasOwnedRoots => ownedRoots is not null;

    internal ValueTask ReceiveCheckpoint(string phase)
        => ownedRoots?.ReceiveCheckpoint(phase) ?? ValueTask.CompletedTask;

    private void WriteXSlot(int index, BeamRegisterSlot value, bool adopt)
    {
        if (!adopt && value.Kind == BeamRegisterSlotKind.Term && values[index].Kind == BeamRegisterSlotKind.Term
            && ReferenceEquals(values[index].ReadTerm(), value.ReadTerm())
            && ownedRoots?.KeepsPublishedTerm(index, value.ReadTerm()) == true)
            return;
        BeamRegisterSlot prepared = ownedRoots?.Prepare(index, value, adopt) ?? value;
        try
        {
            values[index] = prepared;
            ownedRoots?.Commit(index);
        }
        catch
        {
            ownedRoots?.Rollback(index);
            throw;
        }
    }

    // Called only immediately after ownedRoots.Tuple/Cons publishes Candidate.
    // The producer's outer catch performs the same rollback as ordinary writes.
    private void CommitConstructedX(int index, Term value)
    {
        try
        {
            ownedRoots!.RequireConstructedCandidate(index, value);
            values[index] = BeamRegisterSlot.FromTerm(value);
            ownedRoots.Commit(index);
        }
        catch
        {
            ownedRoots?.Rollback(index);
            throw;
        }
    }

    internal void ApplyLiveHint(int count)
    {
        CheckLive(count);
        // Portable terms also own observable magic-reference resources. Dead X
        // slots must not keep a serialized match program alive across a GC.
        ClearXExcept(Enumerable.Range(0, count).ToArray());
    }

    internal Term CompleteGuestReturn(Term value) => ownedRoots?.CompleteGuestReturn(value) ?? value;

    public Term ExportTerm(Term value) => ownedRoots?.Export(value) ?? value;

    internal Term[] ExportArguments(Term[] arguments) => ownedRoots?.ExportArguments(arguments) ?? arguments;

    internal ErlangException ExportException(ErlangException error)
        => ownedRoots is null ? error : OwnedExceptionTransfer.Transfer(owningContext!.Runtime, error, ownedRoots.Export);

    internal IDisposable? ProtectRoots(params Term[] values)
        => ownedRoots?.Protect(Term.Tuple(values));

    internal bool CanReuseListSource(BeamOperand source, BeamOperand firstDestination, Term cell)
    {
        if (source.Kind == firstDestination.Kind && source.Value == firstDestination.Value)
            return false;
        // TypeIndex annotates a register; it does not identify a separate slot.
        if (source.Kind == BeamOperandParameters.X)
            return ownedRoots?.HoldsPublishedTerm((int)source.Value, cell) == true;
        if (source.Kind == BeamOperandParameters.Y && frames.TryPeek(out BeamLocalFrame? local))
            return local.HoldsPublishedTerm((int)source.Value, cell);

        return false;
    }

    internal void WriteListParts(
        string opcode,
        BeamOperand source,
        BeamOperand firstDestination,
        BeamOperand? secondDestination,
        Cons cell
    )
    {
        bool pair = opcode == BeamGeneralOpcodeNames.GetList;
        if (pair && secondDestination is null)
            throw new InvalidDataException(BeamRegisterNames.Unsupported);
        bool sourceKeepsCustody = pair && CanReuseListSource(source, firstDestination, cell);
        using var temporary = HasOwnedRoots && !sourceKeepsCustody ? ProtectRoots(cell) : null;
        Term head = cell.Head;
        Term tail = cell.Tail;
        Write(firstDestination, opcode == BeamGeneralOpcodeNames.GetTail ? tail : head);
        if (pair)
            Write(secondDestination!, tail);
    }

    internal void WriteTuple(BeamOperand destination, IReadOnlyList<Term> children)
    {
        if (ownedRoots is null)
        {
            Write(destination, new TupleTerm(children));

            return;
        }
        using var builder = ProtectRoots(children.ToArray());
        if (destination.Kind == BeamOperandParameters.Y)
        {
            frames.Peek().WriteTuple((int)destination.Value, children);

            return;
        }
        int index = (int)destination.Value;
        try
        {
            Term value = ownedRoots?.Tuple(index, children) ?? new TupleTerm(children);
            CommitConstructedX(index, value);
        }
        catch
        {
            ownedRoots?.Rollback(index);
            throw;
        }
    }

    private bool HoldsPublishedInput(BeamOperand operand, Term value)
    {
        if (ownedRoots is null || operand.Value < 0 || operand.Value > int.MaxValue)
            return false;
        int index = (int)operand.Value;
        if (operand.Kind == BeamOperandParameters.X)
            return index < values.Length && values[index].Kind == BeamRegisterSlotKind.Term
                && ReferenceEquals(values[index].ReadTerm(), value)
                && ownedRoots.HoldsPublishedTerm(index, value);
        if (operand.Kind == BeamOperandParameters.Y && frames.TryPeek(out BeamLocalFrame? local))
            return index < local.Slots && local.ReadSlot(index).Kind == BeamRegisterSlotKind.Term
                && ReferenceEquals(local.Read(index), value)
                && local.HoldsPublishedTerm(index, value);

        return false;
    }

    internal void WriteConsFromOperands(
        BeamOperand destination,
        BeamOperand headSource,
        BeamOperand tailSource,
        Term head,
        Term tail
    ) => WriteConsCore(
        destination,
        head,
        tail,
        HoldsPublishedInput(headSource, head) && HoldsPublishedInput(tailSource, tail)
    );

    // Existing unproven/raw callers retain the original protection path.
    internal void WriteCons(BeamOperand destination, Term head, Term tail)
        => WriteConsCore(
            destination,
            head,
            tail,
            false
        );

    private void WriteConsCore(
        BeamOperand destination,
        Term head,
        Term tail,
        bool inputsPublished
    )
    {
        if (ownedRoots is null)
        {
            Write(destination, new Cons(head, tail));

            return;
        }
        // CURRENT source slots remain registered until the alternate candidate
        // owns the new Cons, including when destination aliases an input.
        using var builder = inputsPublished ? null : ProtectRoots(head, tail);
        if (destination.Kind == BeamOperandParameters.Y)
        {
            frames.Peek().WriteCons((int)destination.Value, head, tail);

            return;
        }
        int index = (int)destination.Value;
        try
        {
            Term value = ownedRoots?.Cons(index, head, tail) ?? new Cons(head, tail);
            CommitConstructedX(index, value);
        }
        catch
        {
            ownedRoots?.Rollback(index);
            throw;
        }
    }
}
