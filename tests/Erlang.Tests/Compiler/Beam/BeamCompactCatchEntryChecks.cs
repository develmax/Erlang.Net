namespace Erlang.Tests;

internal static class BeamCompactCatchEntryChecks
{
    internal const string TestName = "compiler/beam/drops-immediately-overwritten-catch-entry-roots";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_compact_catch_entry).
            -export([probe/0, overwritten/2, retained/2, shadow/2]).

            overwritten(A, B) -> C = catch run(B), {A,C}.
            retained(A, B) -> C = catch run(B), {A,B,C}.
            shadow(A, B) -> C = catch run(A), D = catch run(B), {C,D,A}.
            run({fail,X}) -> throw(X);
            run(V) -> {extra,V}.

            probe() ->
                {a,{extra,b}} = overwritten(a,b), {a,x} = overwritten(a,{fail,x}),
                {a,{fail,x},x} = retained(a,{fail,x}), {{extra,a},y,a} = shadow(a,{fail,y}),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_compact_catch_entry",
            source,
            "287bf14a7f02a84820f4f0e0db0abf5753526574e7a04f33c4de34041eca65a8"
        );
    }
}
