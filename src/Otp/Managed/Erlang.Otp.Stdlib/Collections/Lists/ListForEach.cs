// Derived from lib/stdlib/src/lists.erl (OTP-29.2.1, Apache-2.0).
// Copyright Ericsson AB 1996-2026. See the original notices in Otp/Original.
namespace Erlang;

internal static class ListForEach
{
    private const string Helper = "foreach_1";
    private const int EntryLine = 2637;
    private const int HelperLine = 2640;
    private const int CallbackLine = 2641;

    internal static async ValueTask<Term> Run(ProcessContext context, Term function, Term list)
    {
        using var tail = context.EnterSourceTailCall(ListModuleNames.Module, ListModuleNames.ForEach);
        if (function is not FunctionTerm { Arity: 1 } callback)
            throw new CollectionFrame(
                ListModuleNames.Module,
                ListModuleNames.ForEach,
                2,
                EntryLine
            ).Clause(context, [function, list]);

        var caller = new CollectionFrame(
            ListModuleNames.Module,
            Helper,
            2,
            CallbackLine
        );
        while (list is Cons cell)
        {
            await context.ReduceAsync();
            await caller.Invoke(context, callback, [cell.Head]);
            list = cell.Tail;
        }
        if (list is not Nil)
            throw new CollectionFrame(
                ListModuleNames.Module,
                Helper,
                2,
                HelperLine
            ).Clause(context, [function, list]);

        return Term.A(ListResultAtoms.Ok);
    }
}
