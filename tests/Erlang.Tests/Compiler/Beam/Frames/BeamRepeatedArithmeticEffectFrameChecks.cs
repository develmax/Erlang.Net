namespace Erlang.Tests;

internal static class BeamRepeatedArithmeticEffectFrameChecks
{
    internal const string TestName = "compiler/beam/places-repeated-arithmetic-before-its-effect-frame";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_repeated_arithmetic_effect_frame).
            -export([probe/0, calculate/2, distinct/2, effect/2]).

            calculate(A,B) -> X = A+B, Y = A+B, send(X,Y).
            distinct(A,B) -> X = A+B, Y = A-B, send(X,Y).
            effect(A,B) -> X = A+B, put(first,X), Y = A+B, send(X,Y).
            send(X,Y) -> put(second,{X,Y}), {X,Y}.

            probe() ->
                {7,7} = calculate(5,2), {7,7} = erase(second), {7,3} = distinct(5,2),
                {7,3} = erase(second), {5,5} = effect(2,3), 5 = erase(first), {5,5} = erase(second),
                {'EXIT',{badarith,_}} = (catch effect(no,2)), undefined = get(first), undefined = get(second),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_repeated_arithmetic_effect_frame",
            source,
            "2550b246df419d0bc3ccb5433501c47ad01e05a3c3e472358ecdfe940ef770ba"
        );
    }
}
