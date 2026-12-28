// Derived from lib/stdlib/src/lists.erl (OTP-29.2.1, Apache-2.0).
// Copyright Ericsson AB 1996-2026. See the original notices in Otp/Original.
using System.Numerics;
using static Erlang.ListSublistSource;

namespace Erlang;

internal static class ListSublist
{
    private static readonly CollectionFrame TakeEntry = Site(ListModuleNames.Sublist, 2, TakeLine);
    private static readonly CollectionFrame RangeEntry = Site(ListModuleNames.Sublist, 3, RangeLine);
    private static readonly CollectionFrame HelperEntry = Site(Helper, 2, HelperLine);
    private static readonly CollectionFrame Continue = Site(Helper, 2, RecursionLine);

    private static CollectionFrame Site(string name, int arity, int line) => new(
        ListModuleNames.Module,
        name,
        arity,
        line
    );

    internal static async ValueTask<Term> Range(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        using var entry = context.EnterSourceTailCall(ListModuleNames.Module, ListModuleNames.Sublist);
        if (arguments[1] is not Integer start || start.Value < 1)
            throw RangeEntry.Clause(context, arguments);
        var position = start.Value;
        var list = arguments[0];
        var length = arguments[2];

        // The range clauses defer the length guard until position one.
        // Reaching [] earlier therefore accepts even a noninteger length.
        while (position >= 2)
        {
            await context.ChargeAsync(1);
            if (list is Nil)
                return Nil.Value;
            if (list is not Cons cell)
                throw RangeEntry.Clause(context, [list, new Integer(position), length]);
            list = cell.Tail;
            position--;
        }
        if (list is not (Cons or Nil) || length is not Integer count || count.Value < 0)
            throw RangeEntry.Clause(context, [list, Term.I(1), length]);

        return await Collect(context, list, count.Value);
    }

    internal static async ValueTask<Term> Take(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        using var entry = context.EnterSourceTailCall(ListModuleNames.Module, ListModuleNames.Sublist);
        if (arguments[0] is not (Cons or Nil) || arguments[1] is not Integer count)
            throw TakeEntry.Clause(context, arguments);

        return await Collect(context, arguments[0], count.Value);
    }

    private static async ValueTask<Term> Collect(ProcessContext context, Term list, BigInteger remaining)
    {
        var result = new List<Term>();
        while (remaining.Sign > 0 && list is Cons cell)
        {
            await context.ChargeAsync(1);
            result.Add(cell.Head);
            list = cell.Tail;
            remaining--;
        }
        // A zero count accepts the reached tail without examining it.
        // A negative count in sublist/2 fails inside sublist_2/2.
        if (remaining.Sign < 0 || remaining.Sign > 0 && list is not Nil)
        {
            using var previous = result.Count == 0 ? null : Continue.Enter(context);

            throw HelperEntry.Clause(context, [list, new Integer(remaining)]);
        }

        return Cons.From(result);
    }
}
