namespace Erlang;

public sealed partial class ProcessContext
{
    // beam_common.c apply_fun copies each list head into an X register.
    // Only a resumed, selected erlang:apply/2 can reuse the original
    // arguments. A portable host callback must keep its own input view.
    internal bool TryResumeApply(IManagedHibernateEntry entry, out ValueTask<Term> invocation)
    {
        invocation = default;
        if (!ReferenceEquals(hibernateEntry?.Target, entry) || hibernateRoots is null
            || hibernateRegisters is not [FunctionTerm function, var list]
            || CurrentOwned506 is not { } owned || !owned.OwnsHibernateApplyInputs(hibernateRegisters)
            || !BeamClosureFactory.TryCaptureTransferBinding506(Runtime, function, out var binding)
            || binding?.Execution.Owner is not PreparedBeamImage)
            return false;

        var values = Cons.Items(list).ToArray();
        if (values.Length != function.Arity) return false;

        try
        {
            invocation = InvokeCallable507(
                function,
                values,
                true,
                owned.ReleaseHibernateApplyInputs
            );
        }
        finally
        {
            // The two caller frames already own both inputs. A nested or
            // substituted invocation must never release this entry's roots.
            ReleaseHibernateArguments(entry);
        }

        return true;
    }
}
