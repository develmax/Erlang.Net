namespace Erlang.Tests;

internal static class BeamSafeCallLineBifChecks
{
    internal const string TestName = "compiler/beam/keeps-safe-call-line-analysis-through-safe-bif0";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_safe_call_line_bif).
            -export([probe/0, safe/1, unknown/2, changed/1]).

            safe(X) ->
                P = id(X),
                N = self(),
                {N,element(1,P)}.
            unknown(X, Fun) ->
                P = id(X),
                N = Fun(),
                {N,element(1,P)}.
            changed(X) ->
                P = id(X),
                N = length(P),
                {N,hd(P)}.
            id(X) -> X.

            probe() ->
                Me = self(), {Me,a} = safe({a}), {'EXIT',{badarg,_}} = (catch safe(no)),
                {marker,v} = unknown({v},fun() -> marker end),
                early = (catch unknown(no,fun() -> throw(early) end)),
                {1,x} = changed([x]), {'EXIT',{badarg,_}} = (catch changed([])),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_safe_call_line_bif",
            source,
            "3e913e011be2a8cedff03f5e98523b7f3427c015e2454aa5df4737bd83bc016b"
        );
    }
}
