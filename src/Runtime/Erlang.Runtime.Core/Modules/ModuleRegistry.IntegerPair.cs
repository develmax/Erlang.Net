namespace Erlang;

public sealed partial class ModuleRegistry
{
    // Select both operations under one registry lock. A subsequent reload
    // cannot change the second half of an already selected instruction.
    internal (CanonicalValueBif? Current, CanonicalValueBif? Next) SelectArithmeticInstructions(
        ProcessContext context,
        string operation,
        string? next
    )
    {
        if (!ReferenceEquals(owningRuntime, context.Runtime)
            || !RuntimeActorExecutionTurn.IsOwnedBy(context)
            || context.CurrentOwned506 is not { IsDisposed: false, CanBorrow507: true } owner
            || !ReferenceEquals(owner, OwnedTermInvocation.Active) || !owner.OwnsContext507(context))
            return default;

        lock (gate)
        {
            var current = Selected(operation);

            return (current, current is null || next is null ? null : Selected(next));
        }

        CanonicalValueBif? Selected(string name)
        {
            if (name is not (ErlangOperators.Multiply or ErlangOperators.Plus
                or ErlangOperators.ShiftLeft or ErlangOperators.ShiftRight
                or ErlangOperators.IntegerDivide or ErlangOperators.Remainder))
                return null;
            var key = (ErlangModuleNames.Module, name, 2);

            return !sourceOwners.ContainsKey(key)
                && functions.TryGetValue(key, out var body)
                && body.Target is CanonicalValueBif canonical
                && ReferenceEquals(canonical.Body, body)
                && SelectedOwnedBinding507(key, body) == OwnedBindingKind.LocalValueBif354
                && IsNativeEntry(ErlangModuleNames.Module, name, 2)
                    ? canonical : null;
        }
    }

    // Internal arithmetic opcodes in the JIT do not visit exported entries
    // (save_calls or call tracing). Keep native error capture, owned input
    // and result slots and halt/collection checks for the exact bodies.
    internal static async ValueTask<Term> InvokeArithmeticInstruction(
        ProcessContext context,
        string operation,
        CanonicalValueBif selected,
        Term left,
        Term right
    )
    {
        var runtime = context.Runtime;
        using var atoms = new AtomNameScope(runtime.AtomNames);
        runtime.ThrowIfHalted();
        using var owned = context.EnterOwnedInvocation506([left, right])!;
        if (!owned.CanBorrow507 || !ReferenceEquals(owned, OwnedTermInvocation.Active)
            || !RuntimeActorExecutionTurn.IsOwnedBy(context))
            throw new InvalidOperationException(OwnedBoundaryNames.PublicationChanged);
        owned.BindingKind507 = OwnedBindingKind.LocalValueBif354;
        try
        {
            if (context.BinaryCollectionPending)
                runtime.CheckBinaryHeap(context);
            foreach (var item in owned.Arguments)
                runtime.ObserveIncomingTerm(item);
            var result = await RuntimeExceptionCapture.InvokeNative(
                context,
                selected.Instruction,
                ErlangModuleNames.Module,
                operation,
                owned.Arguments
            );
            runtime.ThrowIfHalted();
            runtime.ObserveIncomingTerm(result);

            return owned.CompleteGuest507(result);
        }
        catch (ErlangException error)
        {
            throw owned.Transfer(error);
        }
        catch (Exception control) when (control is IOwnedControlTransfer)
        {
            throw owned.TransferControl506(control);
        }
    }
}
