namespace Erlang.Tests;

internal static class BeamSafeBifArgumentSlotChecks
{
    internal const string TestName = "compiler/beam/reuses-a-result-slot-through-a-safe-zero-arity-bif";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_safe_bif_argument_slot).
            -export([probe/0, safe/1, unsafe/2, cookie/1]).

            safe(X) -> Prior = id(X), save(node(),X), Prior.
            unsafe(X,F) -> Prior = id(X), save(F(),X), Prior.
            cookie(X) ->
                V = erlang:get_cookie(), erlang:set_cookie(node(), X), V.
            id(X) -> {result,X}.
            save(N,X) -> put(saved,{N,X}).

            probe() ->
                {result,x} = safe(x), {N,x} = erase(saved), true = is_atom(N),
                {result,y} = unsafe(y,fun() -> other end), {other,y} = erase(saved),
                failed = (catch unsafe(z,fun() -> throw(failed) end)), undefined = get(saved),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_safe_bif_argument_slot",
            source,
            "959164873c294c4fae65bd9707e99950f1758abc08b613b8a72d24c2e4f7d920"
        );
    }
}
