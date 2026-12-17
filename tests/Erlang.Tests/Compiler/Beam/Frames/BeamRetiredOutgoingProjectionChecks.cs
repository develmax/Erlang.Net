namespace Erlang.Tests;

internal static class BeamRetiredOutgoingProjectionChecks
{
    internal const string TestName = "compiler/beam/forwards-retired-outgoing-projections";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_retired_outgoing_projection).
            -export([probe/0, project/2, retained/2, kept/2]).

            project({A,B},X) -> V = id(X), use(B,V,A).
            retained({A,B}=T,X) -> V = id(X), {use(B,V,A),T}.
            kept({A,B},X) -> V = id(X), {use(B,V,A),A,B}.
            use(A,B,C) -> {A,B,C}.
            id(X) -> X.

            probe() ->
                T = {a,b}, {b,x,a} = project(T,x), {{b,x,a},T} = retained(T,x),
                {{b,x,a},a,b} = kept(T,x), {'EXIT',{function_clause,_}} = (catch project(other,x)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_retired_outgoing_projection",
            source,
            "a8e377deb4afc48794bf5a9adae9bd3349f950952f5d583f3355109dc96f2bbc"
        );
    }
}
