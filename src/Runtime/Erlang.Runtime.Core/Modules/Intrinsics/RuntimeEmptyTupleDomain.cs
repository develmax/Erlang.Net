namespace Erlang;

internal sealed class RuntimeEmptyTupleDomain
{
    private readonly object gate = new();
    private readonly NativeTermCellBuffer cells;
    private readonly RuntimeEmptyTupleStorage storage;
    private readonly HashSet<RuntimeEmptyTupleLease> holders = new(ReferenceEqualityComparer.Instance);
    private readonly TaskCompletionSource retired = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool ownerOpen = true, retiring, reclaimQueued;
    private int readers;
    internal ProcessRuntime Runtime803 { get; }
    internal TupleTerm Value803 { get; }
    internal Task Retirement803 => retired.Task;

    internal RuntimeEmptyTupleDomain(ProcessRuntime runtime)
    {
        Runtime803 = runtime;
        cells = new NativeTermCellBuffer(RuntimeEmptyTupleNames.AllocationWords);
        try
        {
            cells.WriteHeaders526([EncodedMapHeader.Tuple(RuntimeEmptyTupleNames.Arity)], 0);
            // PIN erl_global_literals.c allocates the following arity-0 safety
            // word too. It is padding for permitted native look-ahead, never a
            // tuple child, another logical header, or process GC payload.
            cells.WriteNumeric556([EncodedMapHeader.Tuple(RuntimeEmptyTupleNames.Arity)], RuntimeEmptyTupleNames.HeaderWords);
            storage = new(this);
            Value803 = new TupleTerm(storage);
        }
        catch
        {
            cells.Dispose();
            throw;
        }
    }

    internal bool IsCanonical803(Term term)
    {
        lock (gate)
            return !retiring && ReferenceEquals(term, Value803)
                && ReferenceEquals(ProcessTermHeap.Storage(term), storage);
    }

    // Initial admission is the actual per-VM intrinsic owner, never an image or
    // bare equal Tuple. This allocates metadata only; native storage already
    // exists before the first process context is constructed.
    internal RuntimeEmptyTupleLease Acquire803(RuntimeEmptyTupleStorage source)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(!ownerOpen || retiring, this);
            if (!ReferenceEquals(source, storage)) throw new InvalidOperationException(RuntimeEmptyTupleNames.InvalidOwner);
            var lease = new RuntimeEmptyTupleLease(this);
            holders.Add(lease);

            return lease;
        }
    }

    internal bool Owns803(RuntimeEmptyTupleStorage source, RuntimeEmptyTupleLease lease)
    {
        lock (gate)
            return !retiring && !lease.IsDisposed && holders.Contains(lease) && ReferenceEquals(source, storage);
    }

    internal bool IsRegisteredCaptureHolder134(ProcessRuntime expectedRuntime, RuntimeEmptyTupleLease lease)
    {
        lock (gate)
            return ReferenceEquals(Runtime803, expectedRuntime) && ReferenceEquals(lease.Domain, this)
                && !retiring && !lease.IsDisposed && holders.Contains(lease)
                && ReferenceEquals(storage.Domain803, this)
                && ReferenceEquals(ProcessTermHeap.Storage(Value803), storage);
    }

    internal RuntimeEmptyTupleRead EnterRead803(RuntimeEmptyTupleStorage source)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(retiring, this);
            if (!ReferenceEquals(source, storage)) throw new InvalidOperationException(RuntimeEmptyTupleNames.InvalidOwner);
            int next = checked(readers + 1);
            var read = new RuntimeEmptyTupleRead(this);
            readers = next;

            return read;
        }
    }

    internal int ReadArity803(RuntimeEmptyTupleStorage source)
    {
        using RuntimeEmptyTupleRead read = EnterRead803(source);
        RequireHeader803();

        return RuntimeEmptyTupleNames.Arity;
    }

    internal void RequireHeader803()
    {
        if (cells.Length != RuntimeEmptyTupleNames.AllocationWords
            || cells.RootedTerms526 != 0 || cells.RawNumericWords556 != RuntimeEmptyTupleNames.SafetyPadWords
            || cells.RawHeaders526 != RuntimeEmptyTupleNames.HeaderWords
            || cells.ReadHeader526(0) != EncodedMapHeader.Tuple(RuntimeEmptyTupleNames.Arity)
            || cells.ReadNumeric556(RuntimeEmptyTupleNames.HeaderWords) != EncodedMapHeader.Tuple(RuntimeEmptyTupleNames.Arity))
            throw new InvalidOperationException(RuntimeEmptyTupleNames.InvalidHeader);
    }

    internal void Release803(RuntimeEmptyTupleLease lease)
    {
        lock (gate)
        {
            if (!holders.Remove(lease)) throw new InvalidOperationException(RuntimeEmptyTupleNames.InvalidOwner);
            BeginRetirement803();
        }
    }

    internal void ReleaseRead803()
    {
        lock (gate)
        {
            if (readers <= 0) throw new InvalidOperationException(RuntimeEmptyTupleNames.InvalidOwner);
            readers--;
            BeginRetirement803();
        }
    }

    internal Task Close803()
    {
        lock (gate)
        {
            ownerOpen = false;
            BeginRetirement803();

            return retired.Task;
        }
    }

    private void BeginRetirement803()
    {
        if (ownerOpen || holders.Count != 0) return;
        retiring = true;
        if (readers != 0 || reclaimQueued) return;
        reclaimQueued = true;
        try
        {
            // No native disposal runs inline under a process/module gate, and
            // the retirement worker inherits no actor or source-image flow.
            if (ExecutionContext.IsFlowSuppressed()) _ = Task.Run(Reclaim803);
            else using (ExecutionContext.SuppressFlow()) _ = Task.Run(Reclaim803);
        }
        catch (Exception error)
        {
            retired.TrySetException(error);
        }
    }

    private void Reclaim803()
    {
        try
        {
            cells.Dispose();
            retired.TrySetResult();
        }
        catch (Exception error)
        {
            retired.TrySetException(error);
        }
    }
}
