namespace Erlang;

internal sealed partial class RuntimeEtsFoundation
{
    internal async ValueTask<Term> CoreCursor420(ProcessContext context, string function, IReadOnlyList<Term> arguments)
    {
        bool initial = arguments.Count == 3;
        if (!initial && arguments[0] is Atom { Name: EtsCursorNames.End }) return arguments[0];
        Term identifier;
        TupleTerm? raw = null;
        if (initial) identifier = arguments[0];
        else
        {
            raw = arguments[0] as TupleTerm;
            if (raw is null || raw.Items.Count < 1) throw new RuntimeEtsCoreFailure(RuntimeEtsCoreCause.None);
            identifier = raw.Items[0];
        }
        RuntimeEtsFoundationTable admitted;
        RuntimeEtsCoreOptions options;
        lock (gate)
        {
            admitted = CoreResolve407(context, identifier, false);
            options = coreOptions407.GetValue(admitted, _ => throw new InvalidOperationException(EtsIndexNames.InvalidIndex));
        }
        EtsCursorState state;
        ReferenceResourceLease<EtsCompiledProgram>? retainedProgram = null;
        try
        {
            if (initial)
            {
                long chunk = EtsCursorTerms.Small(arguments[2]);
                if (chunk <= 0) throw new RuntimeEtsCoreFailure(RuntimeEtsCoreCause.None);
                Term specification = function is EtsCursorNames.Match or EtsCursorNames.MatchObject
                 ? Term.List(Term.Tuple(
                     arguments[1],
                     Nil.Value,
                     Term.List(Term.A(function == EtsCursorNames.Match ? MatchSpecNames.Variables : MatchSpecNames.Whole))
                 )) : arguments[1];
                if (specification is Nil) return Term.A(EtsCursorNames.End);
                MatchSpecProgram program = MatchSpecCompiler.Compile(specification, MatchSpecDialect.Table).Program ?? throw new RuntimeEtsCoreFailure(RuntimeEtsCoreCause.None);
                var bounds = EtsCursorPattern.Analyze(specification, options.KeyPosition);
                if (bounds.Kind == EtsCursorBoundness.Impossible) return Term.A(EtsCursorNames.End);
                state = new() { Tid = identifier, Chunk = chunk, Executable = new EtsCompiledExecutable(program), Initial = true, Bounds = bounds, BoundSingle = bounds.Kind == EtsCursorBoundness.Bound, Reverse = function == EtsCursorNames.SelectReverse ? 1 : 0, EndCondition = bounds.Kind == EtsCursorBoundness.Partial ? (function == EtsCursorNames.SelectReverse ? bounds.Least! : bounds.Most!) : Nil.Value };
            }
            else state = ParseCursor420(
                context,
                raw!,
                options.Kind,
                out retainedProgram
            );
            using var execution = state.Executable.Acquire638(context);
            EtsCursorSnapshot snapshot = CaptureCursor420(
                context,
                admitted,
                state,
                options
            );

            return options.Kind == EtsCoreTableKind.OrderedSet ? await RunTreeCursor420(
                context,
                state,
                snapshot,
                execution
            ) : await RunHashCursor420(
                context,
                state,
                snapshot,
                execution
            );
        }
        finally
        {
            // Per invocation only: do not attach a read lease to a returned raw
            // continuation and retain it between user calls.
            retainedProgram?.Dispose();
        }
    }

    private static EtsCursorState ParseCursor420(
        ProcessContext context,
        TupleTerm raw,
        EtsCoreTableKind kind,
        out ReferenceResourceLease<EtsCompiledProgram>? retainedProgram
    )
    {
        retainedProgram = null;
        var fields = raw.Items;
        bool tree = kind == EtsCoreTableKind.OrderedSet;
        if (tree && fields.Count != EtsCursorNames.TreeArity || !tree && fields.Count is not (EtsCursorNames.HashPublicArity or EtsCursorNames.HashTrapArity)) throw new RuntimeEtsCoreFailure(RuntimeEtsCoreCause.None);
        long chunk = EtsCursorTerms.Small(fields[tree ? 3 : 2]);
        EtsCursorTerms.List(fields[tree ? 5 : 4]);
        long count = EtsCursorTerms.Small(fields[tree ? 7 : 5]);
        long reverse = tree ? EtsCursorTerms.Small(fields[6]) : 0;
        long slot = tree ? 0 : EtsCursorTerms.Small(fields[1]);
        if (!tree && (chunk < 0 || count < 0)) throw new RuntimeEtsCoreFailure(RuntimeEtsCoreCause.None);
        if (!tree && fields.Count == EtsCursorNames.HashTrapArity) _ = EtsCursorTerms.Small(fields[6]);
        if (fields[tree ? 4 : 3] is not ReferenceTerm reference) throw new RuntimeEtsCoreFailure(RuntimeEtsCoreCause.None);
        var lease = context.Runtime.ReferenceResources.AcquireMatchSpec419(reference);
        if (lease is null) throw new RuntimeEtsCoreFailure(RuntimeEtsCoreCause.None);
        bool transferred = false;
        try
        {
            EtsCompiledExecutable executable = lease.Value.Executable;
            var state = new EtsCursorState() { Tid = fields[0], Chunk = chunk, Count = count, Reverse = reverse, Slot = slot, LastKey = tree ? fields[1] : Nil.Value, EndCondition = tree ? fields[2] : Nil.Value, Accumulator = fields[tree ? 5 : 4], Reference = reference, Executable = executable };
            // Handoff only after state construction succeeds; all earlier
            // parse/value/allocation failures keep cleanup in this scope.
            retainedProgram = lease;
            transferred = true;

            return state;
        }
        finally
        {
            if (!transferred)
                lease.Dispose();
        }
    }

    private EtsCursorSnapshot CaptureCursor420(
        ProcessContext context,
        RuntimeEtsFoundationTable admitted,
        EtsCursorState state,
        RuntimeEtsCoreOptions options
    )
    {
        RuntimeEtsReadLease?[] leases;
        int[] slots, positions;
        Term handle;
        int extent;
        lock (gate)
        {
            // Initial name resolution cannot switch generation while compilation/copy runs.
            var table = CoreResolve407(context, admitted.Handle, false);
            if (!ReferenceEquals(table, admitted)) throw new RuntimeEtsCoreFailure(RuntimeEtsCoreCause.Id);
            var index = table.Primary420 ?? throw new InvalidOperationException(EtsIndexNames.InvalidIndex);
            handle = table.Handle;
            extent = index.BucketCount;
            var payloads = new List<RuntimeEtsStoredObject>();
            var locations = new List<int>();
            if (options.Kind == EtsCoreTableKind.OrderedSet)
            {
                slots = Array.Empty<int>();
                foreach (var group in index.Ordered) foreach (var row in group.Rows)
                {
                    payloads.Add(row.Payload);
                    locations.Add(0);
                }
            }
            else
            {
                if (state.Initial && state.Bounds?.HashKeys is { } keys)
                {
                    var bound = new List<int>();
                    foreach (var key in keys)
                    {
                        var group = CoreKeyGroup420(table, key, context.Cancellation);
                        if (group is not null && !group.Deleted)
                        {
                            int slot = index.Slot(CoreHash420(key));
                            if (!bound.Contains(slot)) bound.Add(slot);
                        }
                    }
                    slots = bound.ToArray();
                }
                else if (!state.Initial && (state.Slot < 0 || state.Chunk != 0 && state.Count >= state.Chunk)) slots = Array.Empty<int>();
                else
                {
                    long start = state.Initial ? 0 : state.Slot;
                    if (start >= extent) throw new RuntimeEtsCoreFailure(RuntimeEtsCoreCause.None);
                    slots = Enumerable.Range((int)start, extent - (int)start).ToArray();
                }
                foreach (int slot in slots) foreach (var group in index.Buckets[slot]) for (int i = group.Rows.Length - 1; i >= 0; i--)
                {
                    payloads.Add(group.Rows[i].Payload);
                    locations.Add(slot);
                }
            }
            positions = locations.ToArray();
            leases = new RuntimeEtsReadLease?[payloads.Count];
            try
            {
                for (int i = 0; i < leases.Length; i++)
                {
                    context.Cancellation.ThrowIfCancellationRequested();
                    leases[i] = payloads[i].Acquire();
                }
            }
            catch (Exception error)
            {
                EtsSelectRows.Release(leases, error);
                throw;
            }
        }
        TupleTerm[] materialized;
        Exception? failure = null;
        try
        {
            materialized = EtsSelectRows.Materialize(leases, context.Cancellation);
        }
        catch (Exception error)
        {
            failure = error;
            throw;
        }
        finally
        {
            EtsSelectRows.Release(leases, failure);
        }
        var rows = new EtsCursorRow[materialized.Length];
        for (int i = 0; i < rows.Length; i++) rows[i] = new(positions[i], CoreKey407(materialized[i], options.KeyPosition), materialized[i]);

        return new(
            options.Kind,
            handle,
            extent,
            rows,
            slots
        );
    }

    private static ReferenceTerm CursorProgram420(ProcessContext context, EtsCursorState state)
     => state.Reference ??= context.Runtime.PublishMatchSpec419(context, new EtsCompiledProgram(state.Executable));

    private static async ValueTask<Term> RunHashCursor420(
        ProcessContext context,
        EtsCursorState state,
        EtsCursorSnapshot snapshot,
        EtsCompiledDispatch execution
    )
    {
        Term accumulator = state.Accumulator;
        long got = state.Count, next = state.Initial ? -1 : state.Slot;
        int reductions = 0;
        bool skip = !state.Initial && (next < 0 || state.Chunk != 0 && got >= state.Chunk);
        bool bound = state.Initial && state.Bounds?.HashKeys is not null;
        if (!skip)
        {
            int row = 0;
            next = -1;
            for (int bucket = 0; bucket < snapshot.ScanSlots.Length; bucket++)
            {
                int slot = snapshot.ScanSlots[bucket];
                while (row < snapshot.Rows.Length && snapshot.Rows[row].Slot == slot)
                {
                    context.Cancellation.ThrowIfCancellationRequested();
                    var result = execution.RunCursor638(context, snapshot.Rows[row++].Row);
                    if (result.Matched)
                    {
                        accumulator = new Cons(result.Value, accumulator);
                        got++;
                    }
                    if (++reductions == EtsCursorNames.ScanBudget)
                    {
                        reductions = 0;
                        await Task.Yield();
                    }
                }
                if (!bound && state.Chunk != 0 && got >= state.Chunk)
                {
                    next = bucket + 1 < snapshot.ScanSlots.Length ? snapshot.ScanSlots[bucket + 1] : -1;
                    break;
                }
            }
        }
        if (state.Chunk == 0) return accumulator;
        Term rest = Nil.Value;
        long restCount = 0;
        if (got > state.Chunk)
        {
            restCount = got - state.Chunk;
            rest = EtsCursorTerms.Prefix(
                accumulator,
                restCount,
                !state.Initial,
                out accumulator
            );
        }
        if (rest is not Nil || next >= 0)
        {
            var resource = CursorProgram420(context, state);
            Term tid = state.Initial && state.Tid is Atom ? snapshot.Handle : state.Tid;
            Term cursor = Term.Tuple(
                tid,
                EtsCursorTerms.EncodedSmall(next),
                Term.I(state.Chunk),
                resource,
                rest,
                EtsCursorTerms.EncodedSmall(restCount)
            );

            return Term.Tuple(accumulator, cursor);
        }

        return accumulator is Nil ? Term.A(EtsCursorNames.End) : Term.Tuple(accumulator, Term.A(EtsCursorNames.End));
    }

    private static async ValueTask<Term> RunTreeCursor420(
        ProcessContext context,
        EtsCursorState state,
        EtsCursorSnapshot snapshot,
        EtsCompiledDispatch execution
    )
    {
        bool reverse = state.Reverse != 0;
        bool forward = state.Chunk != 0 ? !reverse : reverse;
        Term accumulator = state.Accumulator;
        long got = state.Count;
        Term? last = null;
        int reductions = 0;
        bool firstSlice = state.Initial;
        for (int scan = 0; scan < snapshot.Rows.Length; scan++)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            var row = snapshot.Rows[forward ? scan : snapshot.Rows.Length - 1 - scan];
            if (state.Initial)
            {
                if (state.BoundSingle && TermOrder.Compare(row.Key, state.Bounds!.Least!) != 0) continue;
                if (state.Bounds?.Kind == EtsCursorBoundness.Partial)
                {
                    Term start = forward ? state.Bounds.Least! : state.Bounds.Most!;
                    int order = EtsCursorPattern.PartlyCompare(start, row.Key);
                    if (forward ? order > 0 : order < 0) continue;
                }
            }
            else
            {
                int order = TermOrder.Compare(row.Key, state.LastKey);
                if (forward ? order <= 0 : order >= 0) continue;
            }
            last = row.Key;
            if (firstSlice && state.EndCondition is not Nil)
            {
                int end = EtsCursorPattern.PartlyCompare(state.EndCondition, row.Key);
                if (forward ? end < 0 : end > 0) break;
            }
            var result = execution.RunCursor638(context, row.Row);
            if (result.Matched)
            {
                accumulator = new Cons(result.Value, accumulator);
                got++;
            }
            if (state.Initial && state.BoundSingle) break;
            if (state.Chunk != 0 && got == state.Chunk) break;
            if (++reductions == EtsCursorNames.ScanBudget)
            {
                // Native resumed traversals deliberately clear sc.end_condition.
                // The supplied raw bound is examined only at a budget trap,
                // after chunk-filled/exhausted paths have already returned.
                if (!firstSlice && state.EndCondition is not Nil)
                {
                    int end = EtsCursorPattern.PartlyCompare(state.EndCondition, row.Key);
                    if (forward ? end < 0 : end > 0) break;
                }
                firstSlice = false;
                reductions = 0;
                await Task.Yield();
            }
        }
        if (state.Chunk == 0) return accumulator;
        if (state.Initial && state.BoundSingle) return accumulator is Nil ? Term.A(EtsCursorNames.End) : Term.Tuple(accumulator, Term.A(EtsCursorNames.End));
        Term continuation;
        if (got < state.Chunk || last is null) continuation = Term.A(EtsCursorNames.End);
        else continuation = Term.Tuple(
            state.Tid,
            last,
            state.EndCondition,
            Term.I(state.Chunk),
            CursorProgram420(context, state),
            Nil.Value,
            Term.I(state.Reverse),
            Term.I(0)
        );
        if (continuation is Atom { Name: EtsCursorNames.End } && got == 0) return continuation;

        return await EtsCursorTerms.ReverseTree(context, accumulator, continuation);
    }
}
