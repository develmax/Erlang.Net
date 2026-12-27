namespace Erlang;

internal sealed partial class OwnedTermInvocation
{
    private (FunctionTerm Function, Action Release)? beamCall;
    private ProcessTermBorrow? beamDispatch;

    internal void TrackBeamCall(FunctionTerm function, Action release)
    {
        if (CanBorrow507 && parent is not null && Frame.KeepsLiveRoot(resultSlot, function))
            beamCall = (function, release);
    }

    internal void TrackBeamDispatch(ProcessTermBorrow borrow)
    {
        if (beamCall is { } call && beamDispatch is null && ReferenceEquals(call.Function, borrow.Value))
            beamDispatch = borrow;
    }

    // The native fun dispatch loan protects header lookup and admission.
    // Only the selected BEAM body can end that specific loan early, after
    // its own X roots and code lease exist. A host callback, compiler entry,
    // redirected lambda, replacement image or mismatched capture must retain
    // the original protection. An independent loan still fixes its slab.
    internal void AdmitBeamCallRegisters(
        PreparedBeamImage image,
        BeamLinkedFunction target,
        IReadOnlyList<Term> arguments,
        IReadOnlyList<Term> captures
    )
    {
        if (beamCall is not { } call || beamDispatch is not { IsDisposed: false } borrow
            || parent is null || parent.disposed || disposed || !CanBorrow507
            || !ReferenceEquals(Active, this) || !ReferenceEquals(context.CurrentOwned506, this)
            || !ReferenceEquals(parent.context, context) || !RuntimeActorExecutionTurn.IsOwnedBy(context)
            || !ReferenceEquals(borrow.Owner, context.TermHeap506) || !ReferenceEquals(borrow.Value, call.Function)
            || !Frame.KeepsLiveRoot(resultSlot, call.Function) || !ReferenceEquals(image.Owner, Runtime.Modules)
            || !BeamClosureFactory.TryCaptureTransferBinding506(Runtime, call.Function, out var binding)
            || binding is null || !ReferenceEquals(binding.Execution.Owner, image) || !ReferenceEquals(binding.Code, image.Code)
            || !ReferenceEquals(binding.Execution.Image, image.ExecutionIdentity.Image)
            || arguments.Count != Arguments.Length || captures.Count != call.Function.Environment.Count)
            return;

        var lambda = binding.Code.Lambdas[binding.TableIndex];
        if (target.Module != image.Name || lambda.Label != target.EntryLabel || lambda.FreeVariables != captures.Count
            || lambda.TotalArity != captures.Count + arguments.Count)
            return;
        for (int i = 0; i < arguments.Count; i++)
            if (!ReferenceEquals(arguments[i], Arguments[i])) return;
        for (int i = 0; i < captures.Count; i++)
            if (!ReferenceEquals(captures[i], call.Function.Environment[i])) return;

        beamCall = null;
        beamDispatch = null;
        call.Release();
        foreach (int slot in argumentSlots) Frame.Clear(slot);
        // Clear only our verified callable root. CompleteGuest507 will still
        // publish into the caller's independent result slot on return.
        Frame.Clear(resultSlot);
        borrow.Dispose();
    }
}
