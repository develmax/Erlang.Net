// Derived from lib/stdlib/src/lists.erl (OTP-29.2.1, Apache-2.0).
// Copyright Ericsson AB 1996-2026. See the original notices in Otp/Original.
using static Erlang.ListFlatMapSource;

namespace Erlang;

internal static class ListFlatMap
{
    // Nested calls reached through a callback return to the same guest
    // address. Keep these identities stable across invocations.
    private static readonly CollectionFrame Transform = Site(CallbackLine);
    private static readonly CollectionFrame Singleton = Site(SingletonLine);
    private static readonly CollectionFrame Concatenation = Site(AppendLine);

    private static CollectionFrame Site(int line) => new(
        ListModuleNames.Module,
        Helper,
        2,
        line
    );

    internal static async ValueTask<Term> Run(ProcessContext context, Term function, Term list)
    {
        using var tail = context.EnterSourceTailCall(ListModuleNames.Module, ListModuleNames.FlatMap);
        if (function is not FunctionTerm { Arity: 1 } callback)
            throw new CollectionFrame(
                ListModuleNames.Module,
                ListModuleNames.FlatMap,
                2,
                EntryLine
            ).Clause(context, [function, list]);

        var pending = new Stack<(Term Value, CollectionFrame Site, IDisposable? Scope)>();
        try
        {
            while (list is Cons cell)
            {
                await context.ReduceAsync();
                var value = await Transform.Invoke(context, callback, [cell.Head]);
                list = cell.Tail;
                if (value is Nil)
                    continue;
                // Consecutive equal return addresses share one stack entry.
                // A single result and the ++ branch have different call sites.
                var site = value is Cons { Tail: Nil } ? Singleton : Concatenation;
                bool same = pending.TryPeek(out var prior) && ReferenceEquals(prior.Site, site);
                pending.Push((value, site, same ? null : site.Enter(context)));
            }
            if (list is not Nil)
                throw Site(HelperLine).Clause(context, [function, list]);

            // A callback can return a bad prefix. OTP evaluates the entire
            // recursive tail first, including any subsequent guest failures.
            Term result = Nil.Value;
            while (pending.TryPop(out var entry))
            {
                entry.Scope?.Dispose();
                result = entry.Value is Cons { Tail: Nil } one
                    ? new Cons(one.Head, result)
                    : await Append(context, entry.Value, result);
            }

            return result;
        }
        finally
        {
            while (pending.TryPop(out var entry))
                entry.Scope?.Dispose();
        }
    }

    private static async ValueTask<Term> Append(ProcessContext context, Term left, Term right)
    {
        try
        {
            return await ErlangListAppend.Invoke(context, [left, right]);
        }
        catch (ErlangException error) when (error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
        {
            using var caller = Site(AppendLine).Enter(context);

            throw RuntimeExceptionCapture.Call(
                context,
                error,
                context.CaptureExecutionChain(),
                ErlangModuleNames.Module,
                ErlangOperators.Append,
                [left, right],
                true
            );
        }
    }
}
