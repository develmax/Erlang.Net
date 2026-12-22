namespace Erlang.Tests;

internal static class BeamPureCallArgumentCycleChecks
{
    internal const string TestName = "compiler/beam/folds-closed-call-argument-cycles";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_pure_call_argument_cycle).
            -export([probe/0, rotate/3, swap/3, keep/3, duplicate/3]).

            rotate(A,B,C) -> call(B,C,A).
            swap(A,B,C) -> call(C,B,A).
            keep({X,Y}=T,B,C) -> {call(B,C,X),Y,T}.
            duplicate(A,B,C) -> call(B,{A,C},B).
            call(A,B,C) -> {A,B,C}.

            probe() ->
                {b,c,a} = rotate(a,b,c), {c,b,a} = swap(a,b,c),
                {{b,c,x},y,{x,y}} = keep({x,y},b,c), {b,{a,c},b} = duplicate(a,b,c),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_pure_call_argument_cycle",
            source,
            "2ce9799b2d9a1f645bb1c3d1f3b6694d2fa02c976a2d8dea9b7eee6eff440f56"
        );
    }
}
