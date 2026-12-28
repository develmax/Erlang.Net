namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    internal void AdoptBeamFunction(ModuleLiteralDomain domain, FunctionTerm function, ProcessTermConstruction construction)
    {
        if (!Monitor.IsEntered(Gate) || !ReferenceEquals(domain, LiteralDomain800) || domain.IsSealed800
            || function.Environment.Count != 0 || function.LocalIdentity is null)
            throw new InvalidOperationException(HeapFunctionLayout.Invalid);
        construction.Admit(function);
        _ = CreateCanonicalLocalFunction(new PreparedCanonicalFunction(function, function.Arity, Array.Empty<Term>()), construction);
    }

    private ProcessTermBorrow BorrowBeamLiteral(
        ProcessContext context,
        ProcessTermFrame frame,
        ProcessTermSequence block,
        ModuleLiteralDomain domain,
        out FunctionTerm function
    )
    {
        using var read = domain.EnterRead800(block);
        lock (Gate)
        {
            function = RequireFunctionEntry(block, out _).Resolve();
            if (block.Count != 0 || !BeamClosureFactory.TryCaptureTransferBinding506(runtime, function, out var binding)
                || binding?.Execution.Owner is not PreparedBeamImage owner
                || !ReferenceEquals(owner.LiteralDomain800, domain))
                throw new InvalidOperationException(HeapFunctionLayout.Invalid);
        }

        // Independent process authority is mandatory. Reading an immutable
        // arena cell cannot grant a lease to an unrooted caller.
        return context.TermHeap506.Borrow(frame, function);
    }
}
