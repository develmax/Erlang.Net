namespace Erlang.Tests;

internal static class BeamTrimmedClosureCallArgumentChecks
{
    internal static async Task Run()
    {
        const string source = """
            -module(beam_trimmed_closure_call_argument).
            -export([probe/0, closed/2, capture/2, joined/3, later/2]).

            closed(A,B) -> V = id(A), use(V,fun(X) -> {fixed,X} end,literal,B).
            capture(A,B) -> V = id(A), use(V,fun(X) -> {A,X} end,literal,B).
            joined(A,B,C) ->
                V = id(A),
                F = case C of yes -> fun(X) -> {v,X} end; no -> fun(X) -> {A,X} end end,
                use(V,F,literal,B).
            later(A,B) -> V = id(A), F = fun(X) -> {V,X} end, {use(V,F,literal,B),F}.
            use(A,F,L,B) -> {A,L,F(B)}.
            id(X) -> X.

            probe() ->
                {a,literal,{fixed,b}} = closed(a,b), {a,literal,{a,b}} = capture(a,b),
                {a,literal,{v,b}} = joined(a,b,yes), {a,literal,{a,b}} = joined(a,b,no),
                {{a,literal,{a,b}},F} = later(a,b), {a,c} = F(c),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_trimmed_closure_call_argument",
            source,
            "c9690b62b989f2b6a0fdf24e886031adb60d2699636b2b8ba6d8d3469319bca0"
        );
    }
}
