namespace Erlang.Tests;

internal static class BeamTerminalPairConstructionRootChecks
{
    internal const string TestName = "compiler/beam/keeps-a-returned-pair-live-through-terminal-construction-heap";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_terminal_pair_construction_root).
            -export([probe/0, build/2, retained/2, parent/2, unknown/1]).

            build(X,P) -> {A,B} = pair(X), [{A,P},B].
            retained(X,P) -> {A,B}=T = pair(X), {T,[{A,P},B],X}.
            parent(X,P) -> {A,B} = pair(X), {C,D} = pair(P), [{A,C},{B,D}].
            unknown(X) -> {A,B} = id(X), [{A,B},A].
            pair(X) -> {key,X}.
            id(X) -> X.

            probe() ->
                [{key,p},x] = build(x,p), {{key,x},[{key,p},x],x} = retained(x,p),
                [{key,key},{x,p}] = parent(x,p), [{a,b},a] = unknown({a,b}),
                {'EXIT',{{badmatch,wrong},_}} = (catch unknown(wrong)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_terminal_pair_construction_root",
            source,
            "240d1151b24a729b4942b12a9849d333ba53577e3b5cfbffc3b93615b61a013d"
        );
    }
}
