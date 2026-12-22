namespace Erlang.Tests;

internal static class BeamSharedFallthroughTailChecks
{
    internal const string TestName = "compiler/beam/folds-call-fallthrough-into-shared-return";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_shared_fallthrough_tail).
            -export([probe/0, shared/2, work/2, framed/2]).

            shared(Mode, X) ->
                case Mode of left -> id(X); right -> X; _ -> alternate end.
            work(Mode,X) ->
                V = case Mode of left -> id(X); right -> X end, {done,V}.
            framed(Mode,X) ->
                A = id(X), case Mode of left -> id(A); right -> A; _ -> {Mode,X} end.
            id(X) -> X.

            probe() ->
                x = shared(left,x), y = shared(right,y), alternate = shared(other,x),
                {done,x} = work(left,x), {done,y} = work(right,y), a = framed(left,a),
                b = framed(right,b), {other,x} = framed(other,x),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_shared_fallthrough_tail",
            source,
            "7e4e75fd08355d0d03c6bc8d8236beb8dd9738079c3662b1b80f2d2265612bba"
        );
    }
}
