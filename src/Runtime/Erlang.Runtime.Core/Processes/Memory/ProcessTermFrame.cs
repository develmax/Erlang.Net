namespace Erlang;

internal sealed partial class ProcessTermFrame : IDisposable
{
    private readonly ProcessTermHeap owner;
    private readonly Dictionary<int, Term> values = new();
    private int nextSlot;
    private bool disposed;
    private bool publicationsClosed553;

    internal ProcessTermFrame(ProcessTermHeap owner) => this.owner = owner;

    internal IEnumerable<Term> Roots => values.Values;
    private volatile bool recipientReleased;
    private volatile int retiredSequenceSlot = -1;

    // The last queue/selector lease can expire under a mailbox monitor.
    // No heap lock, disposal or native callback is allowed there. Physical
    // cleanup stays with the existing retirement worker.
    internal void ReleaseRecipientRoots() => recipientReleased = true;

    internal void ReleaseRecipientSequenceRoot(int slot) => retiredSequenceSlot = slot;

    internal IEnumerable<Term> CollectionRoots
    {
        get
        {
            if (recipientReleased) return Array.Empty<Term>();
            int retired = retiredSequenceSlot;

            return retired < 0 ? Roots : RemainingRoots(retired);
        }
    }

    private IEnumerable<Term> RemainingRoots(int retired)
    {
        foreach (var pair in values)
            if (pair.Key != retired)
                yield return pair.Value;
    }

    internal bool IsDisposed => disposed;

    internal ProcessTermSequence? BorrowedBlock { get; private set; }

    internal void InitializeBorrow506(Term value)
    {
        nextSlot = 1;
        PublishRoot512(0, value, false);
        BorrowedBlock = ProcessTermHeap.Storage(value) as ProcessTermSequence;
    }

    internal int Reserve()
    {
        lock (owner.Gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            ObjectDisposedException.ThrowIf(publicationsClosed553, this);

            return checked(nextSlot++);
        }
    }

    // Two logical mirror identifiers are admitted together before publication.
    // Reserving IDs does not allocate or account for guest heap words.
    internal (int First, int Second) ReservePair507()
    {
        lock (owner.Gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            ObjectDisposedException.ThrowIf(publicationsClosed553, this);
            int first = nextSlot;
            int second = checked(first + 1);
            int after = checked(second + 1);
            nextSlot = after;

            return (first, second);
        }
    }

    // Stop future publication while preserving real reads/GC roots held by
    // receive-snapshot loans after the originating mirror has closed.
    internal void ClosePublications553()
    {
        lock (owner.Gate) publicationsClosed553 = true;
    }

    internal void RequireLive507()
    {
        lock (owner.Gate)
            ObjectDisposedException.ThrowIf(disposed, this);
    }

    internal void Set(int slot, Term value) => SetCore414(slot, value, null);

    internal void SetPublicInput414(int slot, Term value, PublicReceiverFunction receiver)
        => SetCore414(slot, value, receiver);

    private void SetCore414(int slot, Term value, PublicReceiverFunction? receiver)
    {
        lock (owner.Gate) ValidateSlot(slot);
        if (TryPublishImmediate157(
            slot,
            value,
            detachedCopy: true,
            requireOutsideHeap: true
        )) return;
        value = owner.CanonicalizeEmptyTuple803(value);
        using ModuleLiteralRoots? literalRoots = ModuleLiteralRoots.Capture801(owner, value);
        lock (owner.Gate)
        {
            ValidateSlot(slot);
            using var literalAdmission = owner.EnterLiteralAdmission801(literalRoots);
            if (owner.IsAuthenticatedLiteral801(value) || owner.IsOwnedLocal(value))
            {
                PublishRoot512(slot, value);

                return;
            }
        }
        using PreparedTermTransfer prepared = receiver is null
            ? owner.Prepare(this, value) : owner.PreparePublicFunctions414(this, value, receiver);
        using PreparedHeapImport imported = owner.PrepareHeapImport(this, prepared.Portable);
        SetLocalGraph507(slot, imported.Value);
    }

    internal void SetPrepared(int slot, Term portable) => SetPreparedWithLiteral801(slot, portable, null);

    internal void SetPreparedWithLiteral801(int slot, Term portable, ModuleLiteralRoots? carriedLiteral801)
    {
        lock (owner.Gate) ValidateSlot(slot);
        if (TryPublishImmediate157(
            slot,
            portable,
            detachedCopy: false,
            requireOutsideHeap: true
        )) return;
        using PreparedHeapImport imported = owner.PrepareHeapImportWithLiteral801(this, portable, carriedLiteral801);
        SetLocalGraph507(slot, imported.Value);
    }

    internal PreparedHeapImport PrepareDictionaryImport(Term portable, bool reuseExport)
        => owner.PrepareHeapImport(this, portable, reuseExport);

    private void ValidateSlot(int slot)
    {
        ObjectDisposedException.ThrowIf(disposed || publicationsClosed553, this);
        if (slot < 0 || slot >= nextSlot)
            throw new ArgumentOutOfRangeException(nameof(slot));
    }

    internal Term Read(int slot)
    {
        lock (owner.Gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);

            return values[slot];
        }
    }

    // Existing live root only; this grants no new ownership/admission. Callers
    // separately require the actual register cell to be the identical Term.
    internal bool KeepsLiveRoot(int slot, Term value)
    {
        lock (owner.Gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (slot < 0 || slot >= nextSlot)
                throw new ArgumentOutOfRangeException(nameof(slot));
            if (!values.TryGetValue(slot, out Term? current) || !ReferenceEquals(current, value)) return false;
            if (!owner.IsAuthenticatedLiteral801(value))
                _ = owner.IsOwnedLocal(value); // Reject any actual stale/foreign block.

            return true;
        }
    }

    internal Term Retain(Term value)
    {
        int slot = Reserve();
        Set(slot, value);

        return Read(slot);
    }

    internal void Clear(int slot)
    {
        lock (owner.Gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            values.Remove(slot);
            Exception? failure = null;
            try
            {
                ClearLiteralSlot801(slot);
            }
            catch (Exception error)
            {
                failure = error;
            }
            try
            {
                binaryRoots512?.Clear512(slot);
            }
            catch (Exception error)
            {
                failure = failure is null ? error : new AggregateException(failure, error);
            }
            if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }
    }

    public void Dispose()
    {
        lock (owner.Gate)
        {
            if (disposed)
                return;
            disposed = true;
            values.Clear();
            ReleaseRootsAndMagic576();
        }
    }
}
