namespace Erlang.Tests;

internal static class BeamAdvancedOwnedPrefixTrimChecks
{
    internal const string TestName = "compiler/beam/advances-trim-over-a-cleared-prefix";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_advanced_owned_prefix_trim).
            -export([probe/0, trim/3, kept/3, entry/3]).

            trim(A,B,C) -> P = id(A), Q = join(P,B), finish(Q,C).
            kept(A,B,C) -> P = id(A), Q = join(P,B), {finish(Q,C),A,P}.
            entry(A,B,C) ->
                V = case A of skip -> B; _ -> join(id(A),B) end,
                finish(V,C).
            id(X) -> X.
            join(X,Y) -> {X,Y}.
            finish(V,C) -> {done,V,C}.

            probe() ->
                {done,{a,b},c} = trim(a,b,c), {{done,{a,b},c},a,a} = kept(a,b,c),
                {done,b,c} = entry(skip,b,c), {done,{a,b},c} = entry(a,b,c),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_advanced_owned_prefix_trim",
            source,
            "cc4eca78cb9057bb0a74753b739487c59ca7ebeaf4e7e57b955b84e955a8811b"
        );
    }
}
