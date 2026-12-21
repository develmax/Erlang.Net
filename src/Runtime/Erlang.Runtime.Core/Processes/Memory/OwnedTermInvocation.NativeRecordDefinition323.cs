namespace Erlang;

internal sealed partial class OwnedTermInvocation
{
    // Only the canonical records:get_definition body uses this gate for its
    // own fresh scaffold and already-admitted exact image default values.
    // Opaque argument export and all public callback binding rules stay intact.
    internal bool CanAdoptNativeRecordDefinition323(ProcessContext caller)
        => !IsDisposed && CanBorrow507 && BindingKind507 == OwnedBindingKind.Opaque
            && !Frame.IsDisposed && ReferenceEquals(caller.CurrentOwned506, this) && OwnsContext507(caller)
            && parent is { IsDisposed: false, BindingKind507: OwnedBindingKind.CompilerGuest or OwnedBindingKind.PreparedGuest }
            && !parent.Frame.IsDisposed && parent.OwnsContext507(caller) && RuntimeActorExecutionTurn.IsOwnedBy(caller);
}
