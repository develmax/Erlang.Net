// Derived from lib/stdlib/src/lists.erl (OTP-29.2.1, Apache-2.0).
// Copyright Ericsson AB 1996-2026. See the original notices in Otp/Original.
namespace Erlang;

internal static class ListSuffix
{
    private const int LengthLine = 413;

    internal static async ValueTask<Term> Check(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        using var tail = context.EnterSourceTailCall(ListModuleNames.Module, ListModuleNames.Suffix);
        Term suffix = arguments[0];
        Term list = arguments[1];
        // Source evaluation reads the second argument first. If both are
        // improper, that argument must appear in the error_info BIF frame.
        var listLength = await Length(context, list);
        var suffixLength = await Length(context, suffix);
        var delta = listLength.Value - suffixLength.Value;
        if (delta.Sign < 0)
            return Term.A(ErlangBooleanAtoms.False);
        while (delta.Sign > 0)
        {
            await context.ReduceAsync();
            list = ((Cons)list).Tail;
            delta--;
        }

        return CoreModules.Boolean(list.Equals(suffix));
    }

    private static async ValueTask<Integer> Length(ProcessContext context, Term list)
    {
        try
        {
            return (Integer)await ErlangListLength.ReadAsync(context, list);
        }
        catch (ErlangException error) when (error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
        {
            using var caller = new CollectionFrame(
                ListModuleNames.Module,
                ListModuleNames.Suffix,
                2,
                LengthLine
            ).Enter(context);

            throw RuntimeExceptionCapture.Call(
                context,
                error,
                context.CaptureExecutionChain(),
                ErlangModuleNames.Module,
                ErlangModuleNames.Length,
                [list],
                true
            );
        }
    }
}
