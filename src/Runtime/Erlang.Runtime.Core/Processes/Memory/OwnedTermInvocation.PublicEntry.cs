namespace Erlang;

internal sealed partial class OwnedTermInvocation
{
    private (ErlangFunction Body, string Module, string Function)? publicEntry;

    // Only the public ModuleRegistry.Call bridge around a selected BEAM
    // export is a pure handoff. A reentrant invocation or opaque callback
    // may use its original input after the callee returns.
    internal void TrackPublicEntry(
        ErlangFunction body,
        string module,
        string function,
        Term[] arguments
    )
    {
        if (parent is { parent: null, previous: null, publicReceiver414: not null } bridge
            && ReferenceEquals(bridge.Arguments, arguments) && arguments.Length != 0
            && ReferenceEquals(bridge.context, context) && !bridge.disposed)
            publicEntry = (body, module, function);
    }

    internal void AdmitPublicRegisters(PreparedBeamImage image, BeamLinkedFunction target, IReadOnlyList<Term> arguments)
    {
        if (publicEntry is not { } entry || parent is not { } bridge || disposed || bridge.disposed
            || entry.Module != target.Module || entry.Function != target.Name
            || arguments.Count != target.Arity || Arguments.Length != arguments.Count || bridge.Arguments.Length != arguments.Count
            || !ReferenceEquals(Active, this) || !ReferenceEquals(context.CurrentOwned506, this)
            || !RuntimeActorExecutionTurn.IsOwnedBy(context) || BindingKind507 != OwnedBindingKind.PreparedGuest)
            return;

        // Prepared exports can be invoked without passing a new module
        // lease through the dispatch wrapper. Match the admitted delegate
        // itself against the selected image, even across a hot replacement.
        bool canonical = false;
        for (int i = 0; i < image.Bodies.Count; i++)
            if (ReferenceEquals(image.Bodies[i], entry.Body))
            {
                canonical = image.Code.Exports[i].Name == target.Name
                    && image.Code.Exports[i].EntryLabel == target.EntryLabel;
                break;
            }
        if (!canonical) return;

        for (int index = 0; index < arguments.Count; index++)
            if (!ReferenceEquals(Arguments[index], arguments[index]) || !ReferenceEquals(bridge.Arguments[index], arguments[index]))
                return;

        publicEntry = null;
        foreach (int slot in argumentSlots) Frame.Clear(slot);
        foreach (int slot in bridge.argumentSlots) bridge.Frame.Clear(slot);
    }
}
