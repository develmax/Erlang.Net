namespace Erlang;

// Candidate publication stays local; receive snapshots may hold an interest
// in the exact registered CURRENT slot of another mirror in this same heap.
internal sealed partial class BeamOwnedRoots : IDisposable
{
    private readonly ProcessContext context;
    private readonly ProcessTermFrame frame;
    private readonly BeamRootFrame rootHolder;
    private readonly int[] first;
    private readonly int[] second;
    private readonly bool[] alternate;
    private readonly bool[] published;
    private readonly bool[] reservedSlots;
    private readonly BeamRootFrame.Interest?[] borrowedRoots;
    private readonly bool[] pendingSlots;
    private readonly bool[] preparedSlots;
    private readonly bool[] constructedSlots;
    private readonly int[] pendingIndices;
    private readonly long[] slotGenerations;
    private readonly Term?[] pendingValues;
    private readonly Exception?[] cleanupFailures;
    private long nextGeneration;
    private int preparingIndex = -1;
    private bool disposed;

    internal BeamOwnedRoots(ProcessContext context, int count)
    {
        this.context = context;
        frame = context.TermHeap506.Enter();
        try
        {
            rootHolder = new(context.TermHeap506, frame);
            ArgumentOutOfRangeException.ThrowIfNegative(count);
            first = new int[count];
            second = new int[count];
            alternate = new bool[count];
            published = new bool[count];
            reservedSlots = new bool[count];
            borrowedRoots = new BeamRootFrame.Interest?[count];
            pendingSlots = new bool[count];
            preparedSlots = new bool[count];
            constructedSlots = new bool[count];
            pendingIndices = new int[count];
            slotGenerations = new long[count];
            pendingValues = new Term?[count];
            cleanupFailures = new Exception?[checked(count + 1)];
        }
        catch
        {
            frame.Dispose();
            throw;
        }
    }

    private void RequireOpen()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        rootHolder.RequireOpen();
    }

    private void EnsureSlots(int index)
    {
        RequireOpen();
        if (reservedSlots[index]) return;
        var pair = rootHolder.ReservePair();
        first[index] = pair.First;
        second[index] = pair.Second;
        reservedSlots[index] = true;
    }

    // Querying the bank never creates a pending/constructed operation stamp.
    private int Candidate(int index)
    {
        lock (rootHolder.Gate)
        {
            EnsureSlots(index);

            return alternate[index] ? first[index] : second[index];
        }
    }

    private int Current(int index) => alternate[index] ? second[index] : first[index];

    private void ForgetPreparation(int index)
    {
        if (preparingIndex == index) preparingIndex = -1;
        pendingSlots[index] = false;
        preparedSlots[index] = false;
        constructedSlots[index] = false;
        slotGenerations[index] = 0;
        pendingValues[index] = null;
    }

    private (int Slot, long Generation) CandidateForWrite(int index)
    {
        lock (rootHolder.Gate)
        {
            RequireOpen();
            if (preparingIndex >= 0)
                throw new InvalidOperationException(BeamOwnedRootsNames.PendingPreparation);
            int selected = Candidate(index);
            if (!rootHolder.CanWrite(selected))
            {
                selected = rootHolder.Reserve();
                if (alternate[index]) first[index] = selected;
                else second[index] = selected;
            }
            long generation = checked(nextGeneration + 1);
            nextGeneration = generation;
            pendingSlots[index] = true;
            preparingIndex = index;
            pendingIndices[index] = selected;
            slotGenerations[index] = generation;

            return (selected, generation);
        }
    }

    private void MarkPrepared(
        int index,
        int slot,
        long generation,
        Term value,
        bool constructed
    )
    {
        lock (rootHolder.Gate)
        {
            RequireOpen();
            if (!pendingSlots[index] || generation <= 0 || slotGenerations[index] != generation
                || pendingIndices[index] != slot || !ReferenceEquals(frame.Read(slot), value))
                throw new InvalidDataException(BeamConstructedCommitNames.CandidateMismatch);
            pendingValues[index] = value;
            preparedSlots[index] = true;
            constructedSlots[index] = constructed;
        }
    }

    internal BeamRegisterSlot Prepare(int index, BeamRegisterSlot value, bool adopt)
    {
        var candidate = CandidateForWrite(index);
        int slot = candidate.Slot;
        try
        {
            if (value.Kind == BeamRegisterSlotKind.Term)
            {
                Term prepared = adopt
                    ? frame.AdoptGuestInto507(slot, value.ReadTerm())
                    : frame.SetLocalGraph507(slot, value.ReadTerm());
                MarkPrepared(
                    index,
                    slot,
                    candidate.Generation,
                    prepared,
                    false
                );

                return BeamRegisterSlot.FromTerm(prepared);
            }
            frame.SetLocalGraph507(slot, value.RootGraph());
            MarkPrepared(
                index,
                slot,
                candidate.Generation,
                frame.Read(slot),
                false
            );

            return value;
        }
        catch (Exception primary)
        {
            try
            {
                Rollback(index);
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(primary, cleanup);
            }
            throw;
        }
    }

    internal Term Tuple(int index, IReadOnlyList<Term> children)
    {
        var candidate = CandidateForWrite(index);
        int slot = candidate.Slot;
        Term value = frame.CreateTupleInto507(slot, children);
        MarkPrepared(
            index,
            slot,
            candidate.Generation,
            value,
            true
        );

        return value;
    }

    internal Term Cons(int index, Term head, Term tail)
    {
        var candidate = CandidateForWrite(index);
        int slot = candidate.Slot;
        Term value = frame.CreateConsInto507(slot, head, tail);
        MarkPrepared(
            index,
            slot,
            candidate.Generation,
            value,
            true
        );

        return value;
    }

    internal void RequireConstructedCandidate(int index, Term value)
    {
        lock (rootHolder.Gate)
        {
            RequireOpen();
            if (!pendingSlots[index]) throw new KeyNotFoundException();
            if (!preparedSlots[index] || !constructedSlots[index]
                || slotGenerations[index] <= 0 || pendingIndices[index] != Candidate(index)
                || !ReferenceEquals(pendingValues[index], value)
                || !ReferenceEquals(frame.Read(pendingIndices[index]), value))
                throw new InvalidDataException(BeamConstructedCommitNames.CandidateMismatch);
        }
    }

    internal bool HoldsPublishedTerm(int index, Term value)
    {
        lock (rootHolder.Gate)
        {
            RequireOpen();

            return published[index] && (borrowedRoots[index] is { } interest
                ? interest.Matches(value) : ReferenceEquals(frame.Read(Current(index)), value));
        }
    }

    // Existing authenticated custody only; this never admits a new root.
    internal bool KeepsPublishedTerm(int index, Term value)
    {
        lock (rootHolder.Gate)
        {
            RequireOpen();
            if (!published[index] || preparingIndex >= 0 || pendingSlots[index]) return false;

            return borrowedRoots[index] is { } interest
                ? interest.KeepsLiveRoot(value)
                : frame.KeepsLiveRoot(Current(index), value);
        }
    }

    internal bool TryShareCurrent(int index, Term value, BeamOwnedRoots destination)
    {
        if (!ReferenceEquals(context, destination.context)) return false;
        lock (rootHolder.Gate)
        {
            RequireOpen();
            destination.RequireOpen();
            if (destination.published[index] || destination.pendingSlots[index]
                || !HoldsPublishedTerm(index, value)) return false;
            BeamRootFrame.Interest next = borrowedRoots[index] is { } existing
                ? existing.Duplicate() : rootHolder.BorrowOwned(Current(index), value);
            destination.borrowedRoots[index] = next;
            destination.published[index] = true;

            return true;
        }
    }

    internal void Commit(int index)
    {
        lock (rootHolder.Gate)
        {
            RequireOpen();
            if (!pendingSlots[index] || !preparedSlots[index] || slotGenerations[index] <= 0
                || pendingIndices[index] != Candidate(index)
                || !ReferenceEquals(frame.Read(pendingIndices[index]), pendingValues[index]))
                throw new InvalidDataException(BeamConstructedCommitNames.CandidateMismatch);
            bool previousPublished = published[index];
            int previousSlot = Current(index);
            BeamRootFrame.Interest? previousBorrowed = borrowedRoots[index];
            borrowedRoots[index] = null;
            alternate[index] = !alternate[index];
            published[index] = true;
            // A later cleanup error cannot let outer Rollback clear the new
            // CURRENT or treat an old loan as another prepared operation.
            ForgetPreparation(index);
            if (previousBorrowed is not null) previousBorrowed.Dispose();
            else if (previousPublished) rootHolder.ReleaseOwned(previousSlot);
        }
    }

    internal void Rollback(int index)
    {
        lock (rootHolder.Gate)
        {
            RequireOpen();
            if (!pendingSlots[index])
            {
                frame.RequireLive507();

                return;
            }
            int slot = pendingIndices[index];
            ForgetPreparation(index);
            rootHolder.ReleaseOwned(slot);
        }
    }

    internal void Clear(int index)
    {
        lock (rootHolder.Gate)
        {
            RequireOpen();
            ClearCore(index);
        }
    }

    private void ClearCore(int index)
    {
        BeamRootFrame.Interest? borrowed = borrowedRoots[index];
        borrowedRoots[index] = null;
        published[index] = false;
        alternate[index] = false;
        ForgetPreparation(index);
        Exception? firstFailure = null, secondFailure = null, borrowedFailure = null;
        if (reservedSlots[index])
        {
            firstFailure = ReleaseOwnedSlot(rootHolder, first[index]);
            secondFailure = ReleaseOwnedSlot(rootHolder, second[index]);
        }
        try
        {
            borrowed?.Dispose();
        }
        catch (Exception error)
        {
            borrowedFailure = error;
        }
        // Allocate any aggregate only after every independent release ran.
        BeamRootFrame.ThrowCleanup(firstFailure, secondFailure, borrowedFailure);
    }

    private static Exception? ReleaseOwnedSlot(BeamRootFrame holder, int slot)
    {
        try
        {
            holder.ReleaseOwned(slot);

            return null;
        }
        catch (Exception error)
        {
            return error;
        }
    }

    private ProcessTermFrame ExportFrame(Term value)
    {
        RequireOpen();
        for (int index = 0; index < borrowedRoots.Length; index++)
            if (published[index] && borrowedRoots[index] is { } current && current.RefersTo(value))
                return current.Frame(value);

        // Mixed/derived exports retain the existing full borrow/publication
        // path in the destination's own registered anchor frame.
        return frame;
    }

    internal Term CompleteGuestReturn(Term value)
    {
        RequireOpen();
        var invocation = context.CurrentOwned506;
        if (invocation is { IsDisposed: false, CanBorrow507: true }
            && invocation.BindingKind507 != OwnedBindingKind.Opaque
            && invocation.OwnsContext507(context)
            && RuntimeActorExecutionTurn.IsOwnedBy(context))
            return invocation.HoldGuestResult507(value);

        return Export(value);
    }

    internal Term Export(Term value) => context.TermHeap506.Export(ExportFrame(value), value);

    internal Term[] ExportArguments(IReadOnlyList<Term> values)
        => ((TupleTerm)Export(Term.Tuple(values.ToArray()))).Items.ToArray();

    internal IDisposable Protect(Term value)
    {
        RequireOpen();

        return new BeamOwnedTemporary(context, value);
    }

    internal ValueTask ReceiveCheckpoint(string phase) => BeamOwnedCheckpoint.Reach(context, phase);

    public void Dispose()
    {
        lock (rootHolder.Gate)
        {
            if (disposed) return;
            disposed = true;
            int failureCount = 0;
            try
            {
                for (int index = 0; index < published.Length; index++)
                    try
                    {
                        ClearCore(index);
                    }
                    catch (Exception error)
                    {
                        cleanupFailures[failureCount++] = error;
                    }
            }
            finally
            {
                try
                {
                    rootHolder.Close();
                }
                catch (Exception error)
                {
                    cleanupFailures[failureCount++] = error;
                }
            }
            try
            {
                if (failureCount == 1)
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cleanupFailures[0]!).Throw();
                if (failureCount > 1)
                    throw new AggregateException(cleanupFailures.Take(failureCount).Select(error => error!));
            }
            finally
            {
                Array.Clear(cleanupFailures);
            }
        }
    }
}
