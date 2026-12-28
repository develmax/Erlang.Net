// Derived from lib/stdlib/src/lists.erl (OTP-29.2.1, Apache-2.0).
// Copyright Ericsson AB 1996-2026. See the original notices in Otp/Original.
namespace Erlang;

internal static class ListPrefix
{
    private const int EntryLine = 383;

    internal static async ValueTask<Term> Check(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        using var frame = context.EnterSourceTailCall(ListModuleNames.Module, ListModuleNames.Prefix);
        Term prefix = arguments[0];
        Term list = arguments[1];
        await context.ChargeAsync(1);
        while (prefix is Cons first && list is Cons second && first.Head.Equals(second.Head))
        {
            prefix = first.Tail;
            list = second.Tail;
            await context.ChargeAsync(1);
        }

        // OTP only examines the reached tails. Unequal heads can end the
        // comparison before an improper tail becomes an argument.
        if (list is not (Cons or Nil) || prefix is not (Cons or Nil))
            throw new CollectionFrame(
                ListModuleNames.Module,
                ListModuleNames.Prefix,
                2,
                EntryLine
            ).Clause(context, [prefix, list]);

        return Term.A(prefix is Nil ? ErlangBooleanAtoms.True : ErlangBooleanAtoms.False);
    }
}
