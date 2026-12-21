using Erlang;

namespace Erlang.Tests;

internal static class EtsMatchAccess
{
    internal static async Task Enable(ProcessRuntime runtime)
    {
        await runtime.InitializeModulesAsync(registry => RuntimeNativePrimitiveProviders.Register(
            runtime, registry, RuntimeNativePrimitives.EtsStorageCore
        ));
        EtsFoundationAccess.Require(runtime.NativePrimitives.Selection == RuntimeNativePrimitives.EtsStorageCore
            && runtime.NativePrimitives.Bindings.Count == EtsMatchNames.Bodies
            && runtime.NativePrimitives.Bindings.All(binding => binding.Module == EtsMatchNames.ModuleName
                && runtime.Modules.SourceOwner(binding.Module, binding.Function, binding.Arity) is null));
    }

    internal static ValueTask<Term> Call(ProcessContext context, string name, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            EtsMatchNames.ModuleName,
            name,
            arguments
        );

    internal static async Task BadArgument(Func<ValueTask<Term>> operation)
    {
        bool caught = false;
        try
        {
            _ = await operation();
        }
        catch (ErlangException error)
        {
            caught = error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument))
                && error.StackTraceTerm is Cons { Head: TupleTerm { Items.Count: 4 } frame }
                && frame.Items[0].Equals(Term.A(EtsMatchNames.ModuleName))
                && frame.Items[1].Equals(Term.A(EtsMatchNames.Function))
                && Cons.Items(frame.Items[2]).Count() == 2;
        }
        EtsFoundationAccess.Require(caught);
    }
}
