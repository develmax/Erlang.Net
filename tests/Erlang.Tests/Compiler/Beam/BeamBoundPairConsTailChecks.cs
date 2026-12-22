namespace Erlang.Tests;

internal static class BeamBoundPairConsTailChecks
{
    internal const string TestName = "compiler/beam/retains-bound-pair-field-and-defers-terminal-tuple";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_bound_pair_cons_tail).
            -export([probe/0, build/2, reuse/2]).

            build({A,B}, T) ->
                H = mark(A), R = mark(B), [{tag,H,B},R|T].
            reuse({A,B}, T) ->
                H = mark(A), P = {tag,H,B,T}, R = mark(P), [P,R|T].
            mark(X) -> put(seen,X), X.

            probe() ->
                [{tag,a,b},b,c] = build({a,b},[c]), b = get(seen),
                P = {tag,x,y,tail}, [P,P|tail] = reuse({x,y},tail), P = erase(seen),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_bound_pair_cons_tail",
            source,
            "08c357b345efcc6f7428466da9527cd7b8e0039ace7a3fc747474a959f3e5ac6"
        );
    }
}
