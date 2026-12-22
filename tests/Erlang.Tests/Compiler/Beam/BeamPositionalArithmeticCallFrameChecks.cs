namespace Erlang.Tests;

internal static class BeamPositionalArithmeticCallFrameChecks
{
    internal const string TestName = "compiler/beam/moves-positional-arithmetic-before-checked-call-frame";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_positional_arithmetic_call_frame).
            -export([probe/0, select/3, original/3, swap/3]).

            select(X,Y,T) ->
                A = X+1, B = Y+2,
                case call(A,B,T) of {ok,V} -> {V,B,A}; _ -> {error,A,B} end.
            original(X,Y,T) ->
                A = X+1, B = Y+2, {call(A,B,T),X,Y}.
            swap(X,Y,T) -> call(Y+2,X+1,T).
            call(A,B,ok) -> {ok,{A,B}};
            call(_,_,T) -> T.

            probe() ->
                {{4,7},7,4} = select(3,5,ok), {error,4,7} = select(3,5,no),
                {{ok,{4,7}},3,5} = original(3,5,ok), {ok,{7,4}} = swap(3,5,ok),
                {'EXIT',{badarith,_}} = (catch select(no,1,ok)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_positional_arithmetic_call_frame",
            source,
            "8d446ad24675773799d43a790d5e037fe135ebcff965e9e9e56635c4bddc730f"
        );
    }
}
