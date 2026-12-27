namespace Erlang;

internal sealed partial class OwnedTermInvocation
{
    private Cons? spawnArguments;
    internal bool HasSpawnCallback => spawnArguments is not null;
    private ProcessTermBorrow? spawnBorrow;

    internal void TrackSpawnDispatch(ProcessTermBorrow borrow)
    {
        if (parent?.spawnArguments is { } args && ReferenceEquals(args.Head, borrow.Value)
            && Frame.KeepsLiveRoot(resultSlot, borrow.Value))
            spawnBorrow = borrow;
    }

    // erlang.erl spawn(F) dispatches erlang:apply(F, []). The argument
    // list has one private cons and a shared literal tail [[]]. Retain
    // the callable until the selected code and its X roots exist.
    internal FunctionTerm PrepareSpawnCallback(FunctionTerm callback)
    {
        if (!BeamClosureFactory.TryCaptureTransferBinding506(Runtime, callback, out var binding)
            || binding?.Execution.Owner is not PreparedBeamImage)
            return callback;
        int slot = Frame.Reserve();
        Term tail = Runtime.OwnSpawnTail(context, slot);
        spawnArguments = (Cons)Frame.CreateConsInto507(resultSlot, callback, tail);
        Frame.Clear(slot);
        context.SpawnArgumentWords = 0;

        return (FunctionTerm)spawnArguments.Head;
    }

    // Restrict this cut to the first admitted, matching BEAM body of an
    // anonymous process entry. Never clear caller arguments for normal
    // nested fun calls, failed admissions or a substituted code image.
    internal void AdmitSpawnRegisters(BeamLinkedCode code, BeamLinkedFunction target, IReadOnlyList<Term> captures)
    {
        if (parent is not { spawnArguments: { } args, parent: null } entry || entry.disposed || disposed
            || !ReferenceEquals(Active, this) || !ReferenceEquals(context.CurrentOwned506, this)
            || !RuntimeActorExecutionTurn.IsOwnedBy(context)
            || args.Head is not FunctionTerm callback || !Frame.KeepsLiveRoot(resultSlot, callback)
            || spawnBorrow is not { IsDisposed: false } borrow || !ReferenceEquals(borrow.Value, callback)
            || !entry.Frame.KeepsLiveRoot(entry.resultSlot, args)
            || !BeamClosureFactory.TryCaptureTransferBinding506(Runtime, callback, out var binding)
            || binding is null || !ReferenceEquals(binding.Code, code)
            || code.Lambdas[binding.TableIndex].Label != target.EntryLabel
            || captures.Count != callback.Environment.Count)
            return;
        for (int i = 0; i < captures.Count; i++)
            if (!ReferenceEquals(captures[i], callback.Environment[i])) return;

        Frame.Clear(resultSlot);
        entry.Frame.Clear(entry.resultSlot);
        entry.spawnArguments = null;
        // InvokeFunctionBody has finished resolving the native entry.
        // Its finally remains the owner on failed or unrecognized paths.
        spawnBorrow = null;
        borrow.Dispose();
    }
}
