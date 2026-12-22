namespace Erlang.Tests;

internal static class BeamTerminalConstructionScratchChecks
{
    internal const string TestName = "compiler/beam/forwards-reused-terminal-construction-scratch";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_terminal_construction_scratch).
            -export([probe/0, build/3, alias/3, heap/3, join/3]).

            build(A,B,T) -> X = {A,B}, Y = {B,A}, [X,Y|T].
            alias(A,B,T) -> X = {A,T}, Y = {B,X}, {[Y|T],X,T}.
            heap(A,B,T) -> X = {A,B}, V = id(X), [{V,X},B|T].
            join(A,B,T) -> V = case A of a -> id(B); _ -> T end, {V,[A,V|T]}.
            id(X) -> X.

            probe() ->
                [{a,b},{b,a}|t] = build(a,b,t),
                {[{b,{a,t}}|t],{a,t},t} = alias(a,b,t),
                [{{a,b},{a,b}},b|t] = heap(a,b,t),
                {b,[a,b|t]} = join(a,b,t), {t,[u,t|t]} = join(u,b,t),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_terminal_construction_scratch",
            source,
            "e0f29ecc7f734c75692ecd2fca53b1937ff2b0e711c5de92e1b51b2185d9a54c"
        );
    }
}
