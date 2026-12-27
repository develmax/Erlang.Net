namespace Erlang;

internal static class InternalOwnerNative
{
    internal static bool TryCapture(
        ProcessRuntime? owner,
        string module,
        string function,
        int arity,
        out ErlangFunction body
    )
    {
        if (owner is null || module != InternalOwnerNames.Module || ((function, arity) switch
        {
            (InternalOwnerNames.ErasePersistent, 0) => false,
            (InternalOwnerNames.ProcessesNext, 1) => false,
            (InternalOwnerNames.Breakpoint, 3) => !owner.HasDisabledDebugger413,
            _ => true
        }))
        {
            body = null!;

            return false;
        }
        body = async (context, arguments) =>
        {
            if (!ReferenceEquals(context.Runtime, owner) || !ReferenceEquals(context.Runtime.Modules, owner.Modules) || arguments.Count != arity)
                throw new InvalidOperationException(InternalOwnerNames.Foreign);
            owner.RequireInternalActor419(context);
            if (function == InternalOwnerNames.ErasePersistent)
                return await owner.PersistentTerms.EraseAll419(context).ConfigureAwait(false);
            if (function == InternalOwnerNames.Breakpoint)
            {
                owner.RequireDisabledDebuggerActor413(context);
                throw context.CaptureNativeFailure(
                    new ErlangException(ErlangErrorReasons.UndefinedFunction),
                    module,
                    function,
                    arguments
                );
            }
            if (arguments[0] is not Integer cursor || cursor.Value < 0 || cursor.Value > int.MaxValue)
                throw context.CaptureNativeFailure(
                    new ErlangException(ErlangErrorReasons.BadArgument),
                    module,
                    function,
                    arguments
                );
            ProcessTableBatch? batch;
            try
            {
                batch = owner.ReadNativeProcessBatch419(context, (int)cursor.Value);
            }
            catch (ErlangException error)
            {
                throw context.CaptureNativeFailure(
                    error,
                    module,
                    function,
                    arguments
                );
            }
            if (batch is null) return Term.A(ProcessTableNames.None);
            Term result = Term.Tuple(Term.I(batch.Cursor), Term.List(batch.Processes.Cast<Term>().ToArray()));
            await context.BumpBifReductionsAsync((batch.Cursor - (int)cursor.Value) / ProcessTableParameters.NativeIndexesPerReduction + 1);

            return result;
        };

        return true;
    }
}
