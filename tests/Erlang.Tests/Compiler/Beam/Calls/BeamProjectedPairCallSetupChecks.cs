namespace Erlang.Tests;

internal static class BeamProjectedPairCallSetupChecks
{
    internal const string TestName = "compiler/beam/routes-returned-pair-fields-to-next-call-and-retained-slot";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_projected_pair_call_setup).
            -export([probe/0, route/2, keep/2, switched/2]).

            route(X,P) -> {A,B} = id(X), {consume(B,P),A}.
            keep(X,P) -> {A,B}=T = id(X), {consume(B,P),A,T,X}.
            switched(X,P) -> {A,B} = id(X), {consume(P,B),A}.
            consume(A,B) -> {A,B}.
            id(X) -> X.

            probe() ->
                T = {a,b}, {{b,p},a} = route(T,p), {{b,p},a,T,T} = keep(T,p),
                {{p,b},a} = switched(T,p), {'EXIT',{{badmatch,wrong},_}} = (catch route(wrong,p)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_projected_pair_call_setup",
            source,
            "aafbe030d55259d7bd655d82d936a15c917f2bbacbe15f91df0351b77f305b38"
        );
    }
}
