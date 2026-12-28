// Derived from lib/stdlib/src/lists.erl (OTP-29.2.1, Apache-2.0).
// Copyright Ericsson AB 1996-2026. See the original notices in Otp/Original.
using static Erlang.ListMapFoldLeftSource;

namespace Erlang;

internal static class ListMapFoldLeft
{
    private static readonly CollectionFrame Entry = Site(ListModuleNames.MapFoldLeft, EntryLine);
    private static readonly CollectionFrame HelperEntry = Site(Helper, HelperLine);
    private static readonly CollectionFrame Transform = Site(Helper, CallbackLine);
    private static readonly CollectionFrame Continue = Site(Helper, RecursionLine);

    private static CollectionFrame Site(string name, int line) => new(
        ListModuleNames.Module,
        name,
        3,
        line
    );

    internal static async ValueTask<Term> Run(
        ProcessContext context,
        Term function,
        Term accumulator,
        Term list
    )
    {
        using var tail = context.EnterSourceTailCall(ListModuleNames.Module, ListModuleNames.MapFoldLeft);
        if (function is not FunctionTerm { Arity: 2 } callback)
            throw Entry.Clause(context, [function, accumulator, list]);

        var transformed = new List<Term>();
        IDisposable? continuation = null;
        try
        {
            while (list is Cons cell)
            {
                await context.ReduceAsync();
                var value = await Transform.Invoke(context, callback, [cell.Head, accumulator]);
                if (value is not TupleTerm { Items: [var item, var next] })
                    throw Transform.Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), value));
                transformed.Add(item);
                accumulator = next;
                list = cell.Tail;
                // All pending recursive calls in this invocation have the
                // same return address and form a single guest stack entry.
                continuation ??= Continue.Enter(context);
            }
            if (list is not Nil)
                throw HelperEntry.Clause(context, [function, accumulator, list]);

            return Term.Tuple(Cons.From(transformed), accumulator);
        }
        finally
        {
            continuation?.Dispose();
        }
    }
}
