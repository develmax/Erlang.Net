namespace Erlang;

internal sealed partial class OwnedTermInvocation
{
    private (string Module, string Function)? spawnMfa;

    // erl_create_process copies the argument list to the child heap. The
    // caller's private elements have already been imported, individually,
    // under argumentSlots. Build the spine over those exact child terms.
    // Shared literal tails are admitted with their original graph lease.
    internal void PrepareSpawnMfa(
        string module,
        string function,
        Term list,
        ModuleLiteralRoots? literals
    )
    {
        int count = 0;
        Term tail = list;
        while (tail is Cons cell && !Runtime.IsSharingLiteral425(cell))
        {
            count++;
            tail = cell.Tail;
        }
        if (count > Arguments.Length || tail is Nil && count != Arguments.Length)
            throw new InvalidOperationException(RuntimeProcessPayloadNames.Invalid);
        if (tail is not Nil)
        {
            Frame.SetPreparedWithLiteral801(resultSlot, tail, literals);
            tail = Frame.Read(resultSlot);
        }
        while (count > 0)
            tail = Frame.CreateConsInto507(resultSlot, Arguments[--count], tail);
        // The actual argv roots now serve apply/3. Neither the copied spine
        // nor an admission estimate is a root after argument unpacking.
        if (Arguments.Length != 0) Frame.Clear(resultSlot);
        context.SpawnArgumentWords = 0;
        spawnMfa = (module, function);
    }

    // Hibernation has already materialized and consumed the list spine.
    // Use the same verified three-frame handoff once all X roots exist.
    internal void PrepareResumedMfa(string module, string function)
        => spawnMfa = (module, function);

    internal void AdmitSpawnMfaRegisters(BeamLinkedFunction function, IReadOnlyList<Term> arguments)
    {
        // The normal VM MFA path is root -> CallInto506 -> selected guest.
        // Exclude indirect calls, compiler trampolines, hooks and replacement
        // code. Do not drop any frame until all X roots have been published.
        if (parent is not { parent: { parent: null, spawnMfa: { } target } entry } bridge
            || disposed || bridge.disposed || entry.disposed
            || !ReferenceEquals(Active, this) || !ReferenceEquals(context.CurrentOwned506, this)
            || !RuntimeActorExecutionTurn.IsOwnedBy(context) || BindingKind507 != OwnedBindingKind.PreparedGuest
            || target.Module != function.Module || target.Function != function.Name || function.Arity != arguments.Count
            || !SameInputs(this) || !SameInputs(bridge) || !SameInputs(entry))
            return;

        entry.spawnMfa = null;
        ReleaseInputs(this);
        ReleaseInputs(bridge);
        ReleaseInputs(entry);

        bool SameInputs(OwnedTermInvocation activation)
        {
            if (activation.Arguments.Length != arguments.Count || !ReferenceEquals(activation.context, context))
                return false;
            for (int index = 0; index < arguments.Count; index++)
                if (!ReferenceEquals(arguments[index], activation.Arguments[index]))
                    return false;

            return true;
        }

        static void ReleaseInputs(OwnedTermInvocation activation)
        {
            foreach (int slot in activation.argumentSlots)
                activation.Frame.Clear(slot);
        }
    }
}
