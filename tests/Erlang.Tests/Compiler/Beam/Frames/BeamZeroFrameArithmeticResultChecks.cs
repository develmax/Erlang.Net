namespace Erlang.Tests;

internal static class BeamZeroFrameArithmeticResultChecks
{
    internal const string TestName = "compiler/beam/forwards-an-arithmetic-argument-across-a-zero-frame";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_zero_frame_arithmetic_result).
            -export([probe/0, pass/2, guarded/2, retained/2]).

            pass(X,Y) -> consume(X+1,Y).
            guarded(X,Y) when X+1 > Y -> consume(X+1,Y);
            guarded(X,Y) -> {reject,X,Y}.
            retained(X,Y) -> {consume(X+1,Y),X}.
            consume(A,B) -> {A,B}.

            probe() ->
                {3,1} = pass(2,1), {3,1} = guarded(2,1), {reject,1,3} = guarded(1,3),
                {reject,no,2} = guarded(no,2), {{3,1},2} = retained(2,1),
                {'EXIT',{badarith,_}} = (catch pass(no,1)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_zero_frame_arithmetic_result",
            source,
            "d312e2ef2301a04bc474481e4ec584efebe12a97c70e8153c8b16ee9d74207e3"
        );
    }
}
