namespace Erlang;

public sealed partial class ProcessContext
{
    internal ValueTask<Term> InvokeGuestFunction507(FunctionTerm function, IReadOnlyList<Term> arguments)
        => InvokeCallable507(function, arguments, false);

    internal ValueTask<Term> InvokeBeamFunction(FunctionTerm function, IReadOnlyList<Term> arguments, Action? admitted)
        => InvokeCallable507(
            function,
            arguments,
            false,
            admitted
        );

    // A library may keep several callback results in CLR locals. The
    // caller's single return register is overwritten by the next call.
    // Detach the result from the still-rooted callee before releasing it.
    internal ValueTask<Term> InvokeLibraryCallback(FunctionTerm function, IReadOnlyList<Term> arguments)
        => InvokeCallable507(function, arguments, true);

    private ValueTask<Term> InvokeCallable507(
        FunctionTerm function,
        IReadOnlyList<Term> arguments,
        bool portable,
        Action? admitted = null
    )
        => !OwnedExecutionEnabled683 || !RuntimeActorExecutionTurn.IsOwnedBy(this)
            || CurrentOwned506 is not { IsDisposed: false }
            // The optimized external/canonical paths bypass FunctionTerm.Invoke.
            // Keep its declared-arity failure before any external MFA lookup.
            || function.Arity != arguments.Count
            ? function.Invoke(this, arguments) : AwaitGuestFunction507(
                function,
                arguments,
                portable,
                admitted
            );

    private async ValueTask<Term> AwaitGuestFunction507(
        FunctionTerm function,
        IReadOnlyList<Term> arguments,
        bool portable,
        Action? onAdmission
    )
    {
        bool external = Runtime.Functions.IsExternalEntry(function);
        bool canonical = RuntimeStoredFunctionRecipes.TryCaptureTransfer506(Runtime, function, out var recipe)
            && recipe is ICanonicalGuestRecipe admitted && admitted.AdmittedTo507(Runtime);
        if (!external && !canonical)
            return await function.Invoke(this, arguments);
        using var owned = EnterOwnedInvocation506(arguments)!;
        owned.MarkCompilerFactory507();
        owned.HoldGuestResult507(function); // Root callable + environment before any await.
        if (!external && onAdmission is not null)
            owned.TrackBeamCall(function, onAdmission);
        try
        {
            Term result = external
                ? await Runtime.Modules.CallInto506(
                    this,
                    function.ExternalIdentity!.Module.Name,
                    function.ExternalIdentity.Function.Name,
                    owned.Arguments
                )
                : await function.InvokeDirect506(this, owned.Arguments);

            return portable ? owned.Export(result) : owned.CompleteGuest507(result);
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
