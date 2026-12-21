namespace Erlang;

// Existing queue custody is the ONLY native source owner during reservation.
// A source use is metadata interest in that exact operation, not a BinRef +1.
internal sealed class ReadonlyTraceSource : IDisposable
{
    private readonly ProcessContext receiver;
    private readonly MailboxMessageFragment fragment;
    private IDisposable? operation;
    private int references = 1;
    private int released;
    private Dictionary<BitString, ReadonlyTraceBinary>? binaries;
    internal ProcessRuntime Runtime => receiver.Runtime;
    internal ProcessContext Receiver817 => receiver;
    internal Term Value { get; }

    private ReadonlyTraceSource(
        ProcessContext receiver,
        MailboxMessageFragment fragment,
        Term value,
        IDisposable operation
    )
    {
        this.receiver = receiver;
        this.fragment = fragment;
        Value = value;
        this.operation = operation;
    }

    // Called with the original Entry still owned (normally R/M). No native
    // field, arbitrary source graph or new image authority is inspected here.
    internal static ReadonlyTraceSource? CaptureEntry(
        ProcessContext receiver,
        MailboxEntryCustody custody,
        Term exactEntryValue
    )
    {
        if (!custody.IsRecipient817(receiver.Mailbox.PayloadRetirements593)
            || custody.RecipientFragment is not { } fragment
            || !ReferenceEquals(fragment.Value, exactEntryValue)
            || !ReferenceEquals(fragment.HeapOwner.Runtime524, receiver.Runtime)
            || !fragment.OwnsHeap && !ReferenceEquals(fragment.HeapOwner, receiver.TermHeap506)) return null;
        IDisposable operation = custody.BorrowOperation();
        try
        {
            return new(
                receiver,
                fragment,
                exactEntryValue,
                operation
            );
        }
        catch
        {
            operation.Dispose();
            throw;
        }
    }

    internal bool ValidateOutsideGates()
    {
        Runtime.AssertSequenceTracePreparation();
        if (receiver.Mailbox.DeferredGateHeld) throw new InvalidOperationException(ReadonlyTraceNames.Invalid);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref operation) is null, this);
        if (!fragment.HasSingleReadonlyValueSlot817()) return false;
        var found = new Dictionary<BitString, ReadonlyTraceBinary>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<Term>();
        var seen = new HashSet<Term>(ReferenceEqualityComparer.Instance);
        pending.Push(Value);
        int remaining = ReadonlyTraceNames.MaximumSourceNodes;
        ProcessTermHeap heap = fragment.HeapOwner;
        lock (heap.Gate)
        {
            while (pending.TryPop(out Term? value))
            {
                if (!seen.Add(value)) continue;
                if (--remaining < 0) return false;
                if (value is Atom or Nil || value is Integer integer && ProcessTermHeap.IsImmediateInteger559(integer))
                    continue;
                if (ProcessTermHeap.Storage(value) is not ProcessTermSequence block
                    || !ReferenceEquals(block.Owner, heap) || heap.LiteralDomain800 is not null
                    || !heap.IsOwnedLocal(value) || block.IsMutableSequenceToken814) return false;
                if (value is BitString bits)
                {
                    if (!heap.TryCaptureReadonlyTraceBinary817(bits, out ReadonlyTraceBinary? captured)) return false;
                    found.Add(bits, captured!);
                }
                else if (value is Cons cons)
                {
                    pending.Push(cons.Tail);
                    pending.Push(cons.Head);
                }
                else if (value is TupleTerm tuple)
                {
                    if (tuple.Items.Count > ReadonlyTraceNames.MaximumSourceNodes) return false;
                    for (int index = tuple.Items.Count - 1; index >= 0; index--) pending.Push(tuple.Items[index]);
                }
                else return false;
            }
        }
        binaries = found;

        return true;
    }

    internal ReadonlyTraceSource Retain()
    {
        int old = Volatile.Read(ref references);
        while (old > 0)
        {
            int next = checked(old + 1);
            int observed = Interlocked.CompareExchange(ref references, next, old);
            if (observed == old) return this;
            old = observed;
        }
        throw new ObjectDisposedException(nameof(ReadonlyTraceSource));
    }

    internal ReadonlyTraceBinary Binary(BitString value)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref operation) is null, this);
        if (binaries is null || !binaries.TryGetValue(value, out ReadonlyTraceBinary? result))
            throw new InvalidOperationException(ReadonlyTraceNames.Unsupported);

        return result;
    }

    internal void RequireValidated()
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref operation) is null, this);
        if (binaries is null) throw new InvalidOperationException(ReadonlyTraceNames.Unsupported);
    }

    internal void ReleaseUse()
    {
        int remaining = Interlocked.Decrement(ref references);
        if (remaining < 0) throw new InvalidOperationException(ReadonlyTraceNames.Invalid);
        if (remaining == 0) Interlocked.Exchange(ref operation, null)?.Dispose();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref released, 1) == 0) ReleaseUse();
    }
}
