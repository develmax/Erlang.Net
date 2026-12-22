namespace Erlang.Tests;

internal static class BeamSharedCheckedCallSpillChecks
{
    internal const string TestName = "compiler/beam/shares-checked-call-result-spills-across-tag-check-edges";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_shared_checked_call_spill).
            -export([probe/0, select/2, saved/2, change/2]).

            select(X,P) ->
                R = id(X), case R of {left,V} -> {id(V),R,P}; {right,V} -> {id(P),V,R}; _ -> {other,R} end.
            saved(X,P) ->
                R = id(X), case R of {ok,V} -> {id(V),P,R}; _ -> {id(P),R,X} end.
            change(X,P) -> R = id(X), S = id(P), {R,S}.
            id(X) -> X.

            probe() ->
                L = {left,a}, R = {right,b}, {a,L,p} = select(L,p), {p,b,R} = select(R,p),
                {other,x} = select(x,p), {p,no,no} = saved(no,p), {L,R} = change(L,R),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_shared_checked_call_spill",
            source,
            "4d65eee80db85201b89701c952651936eb9cf07963744b7a1e8fc1d9e7b6fe10"
        );
    }
}
