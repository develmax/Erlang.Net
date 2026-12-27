namespace Erlang;

internal sealed partial class RuntimeEtsFoundation
{
    internal Term CoreSelect409(
        ProcessContext context,
        Term identifier,
        Term specification,
        bool reverse = false
    )
    {
        RuntimeEtsFoundationTable admitted;
        RuntimeEtsCoreOptions metadata;
        lock (gate)
        {
            admitted = CoreResolve407(context, identifier, false);
            if (specification is Nil)
                return Nil.Value;
            metadata = coreOptions407.GetValue(admitted, _ => throw new InvalidOperationException(EtsIndexNames.InvalidIndex));
        }

        context.Cancellation.ThrowIfCancellationRequested();
        MatchSpecCompilation compiled;
        try
        {
            compiled = MatchSpecCompiler.Compile(specification, MatchSpecDialect.Table);
        }
        catch (ErlangException error) when (error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
        {
            throw new RuntimeEtsCoreFailure(RuntimeEtsCoreCause.None);
        }
        var program = compiled.Program ?? throw new RuntimeEtsCoreFailure(RuntimeEtsCoreCause.None);

        // OTP implements select/2 with the same scan as select/3 and a zero
        // chunk size. Match the cursor's bound-slot order and bag direction.
        // CaptureCursor420 rechecks the admitted table and releases every
        // storage lease before any match program can run.
        var state = new EtsCursorState
        {
            Tid = identifier,
            Initial = true,
            Bounds = metadata.Kind == EtsCoreTableKind.OrderedSet
                ? null : EtsCursorPattern.Analyze(specification, metadata.KeyPosition)
        };
        var snapshot = CaptureCursor420(
            context,
            admitted,
            state,
            metadata
        );

        // Both kernels prepend matches. Only ordered_set reverses the scan
        // direction for the ordinary (ascending) select.
        bool descending = metadata.Kind == EtsCoreTableKind.OrderedSet && !reverse;
        Term result = Nil.Value;
        for (int index = 0; index < snapshot.Rows.Length; index++)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            int position = descending ? snapshot.Rows.Length - 1 - index : index;
            MatchSpecResult selected = program.Run(context, snapshot.Rows[position].Row, MatchSpecRunMode.Production);
            if (selected.Matched)
                result = new Cons(selected.Value, result);
        }

        return result;
    }
}
