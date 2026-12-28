namespace Erlang;

internal sealed partial class RuntimeEtsFoundation
{
    internal ValueTask<Term> CoreSelect409(
        ProcessContext context,
        Term identifier,
        Term specification,
        bool reverse = false
    ) => SelectRows(
        context,
        identifier,
        specification,
        reverse,
        countOnly: false
    );

    private async ValueTask<Term> SelectRows(
        ProcessContext context,
        Term identifier,
        Term specification,
        bool reverse,
        bool countOnly
    )
    {
        RuntimeEtsFoundationTable admitted;
        RuntimeEtsCoreOptions metadata;
        lock (gate)
        {
            admitted = CoreResolve407(context, identifier, false);
            if (specification is Nil)
                return countOnly ? Term.I(0) : Nil.Value;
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

        // Zero-sized chunks use the same traversal, bounds and trap rules.
        // Exact-key tree lookups avoid traversal. A bound hash still visits
        // every live row of the selected buckets.
        var bounds = EtsCursorPattern.Analyze(specification, metadata.KeyPosition);
        var state = EtsCursorState.Begin(
            identifier,
            bounds,
            program,
            reverse,
            chunk: 0,
            countOnly
        );

        return await ScanCursor420(
            context,
            admitted,
            state,
            metadata
        );
    }
}
