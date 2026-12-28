namespace Erlang;

internal sealed partial class RuntimeEtsFoundation
{
    internal async ValueTask<Term> CoreSelectDelete412(ProcessContext context, Term identifier, Term specification)
    {
        RuntimeEtsFoundationTable admitted;
        RuntimeEtsCoreOptions options;
        lock (gate)
        {
            // Writable table/access validation retains native precedence over malformed specs.
            admitted = CoreResolve407(context, identifier, true);
            if (specification is Nil) return Term.I(0);
            options = coreOptions407.GetValue(admitted, _ => throw new InvalidOperationException(EtsIndexNames.InvalidIndex));
        }
        MatchSpecProgram program;
        try
        {
            program = MatchSpecCompiler.Compile(specification, MatchSpecDialect.Table).Program
                ?? throw new RuntimeEtsCoreFailure(RuntimeEtsCoreCause.None);
        }
        catch (ErlangException error) when (error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
        {
            throw new RuntimeEtsCoreFailure(RuntimeEtsCoreCause.None);
        }

        var matches = new Dictionary<long, RuntimeEtsStoredObject>();

        void Stage(RuntimeEtsObjectSlot source, Term value)
        {
            if (value is Atom { Name: ErlangBooleanAtoms.True })
                matches.Add(source.Id, source.Payload);
        }

        var state = EtsCursorState.Begin(
            identifier,
            EtsCursorPattern.Analyze(specification, options.KeyPosition),
            program,
            reverse: false,
            chunk: 0,
            mutation: new EtsScanMutation(Replacing: false, Stage)
        );
        await ScanCursor420(
            context,
            admitted,
            state,
            options
        );

        Task retirement;
        long count = 0;
        lock (gate)
        {
            // Preserve original table generation after named deletion/recreation.
            var table = CoreResolve407(context, admitted.Handle, true);
            if (!ReferenceEquals(table, admitted)) throw new RuntimeEtsCoreFailure(RuntimeEtsCoreCause.Id);
            context.Cancellation.ThrowIfCancellationRequested();
            if (matches.Count == 0) return Term.I(0);
            var removed = new List<RuntimeEtsStoredObject>();
            var next = new Dictionary<long, RuntimeEtsObjectSlot>();
            var order = new LinkedList<RuntimeEtsObjectSlot>();
            foreach (RuntimeEtsObjectSlot current in CoreRows420(table))
            {
                context.Cancellation.ThrowIfCancellationRequested();
                // Existing writers rebuild wrappers for unchanged rows while
                // preserving their monotonic ID and payload. New/overwritten
                // rows have a different identity and must survive stale matches.
                if (matches.TryGetValue(current.Id, out var payload)
                    && ReferenceEquals(current.Payload, payload))
                {
                    removed.Add(current.Payload);
                    count++;
                }
                else
                {
                    var slot = new RuntimeEtsObjectSlot(current.Id, current.Payload);
                    slot.Link = order.AddLast(slot);
                    next.Add(slot.Id, slot);
                }
            }
            context.Cancellation.ThrowIfCancellationRequested();
            var change420 = CoreStageIndex420(
                table,
                order,
                removed,
                context.Cancellation
            );
            var prepared = CorePrepareRetirement407(context.Self, change420.Retired);
            CorePublishIndex420(table, change420);
            retirement = CoreBeginRetirement407(prepared);
        }
        // No snapshot lease remains; cancellation after commit cannot skip drain.
        await retirement.ConfigureAwait(false);

        return Term.I(count);
    }
}
