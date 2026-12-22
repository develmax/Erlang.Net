namespace Erlang.Tests;

internal static class BeamCheckedPayloadStackOrderChecks
{
    internal const string TestName = "compiler/beam/orders-checked-payload-stack-loads-before-the-clear";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_checked_payload_stack_order).
            -export([probe/0, payload/2, other/2, retained/2]).

            payload({ok,A,B}, X) -> V = id(X), finish(A,V,B);
            payload(T, X) -> {T,X}.
            other({ok,A,_},{ok,_,B}) -> finish(B,id(A),A).
            retained({ok,A,B}=T,X) -> V = id(X), {finish(A,V,B),T,V}.
            id(X) -> X.
            finish(A,B,C) -> {A,B,C}.

            probe() ->
                T = {ok,a,b}, {a,x,b} = payload(T,x), {bad,x} = payload(bad,x),
                {d,a,a} = other(T,{ok,c,d}), {{a,x,b},T,x} = retained(T,x),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_payload_stack_order",
            source,
            "fd0e0f6a956df05ad1eef22d3c3090dce3f2a86c2628df82a8eea42c6f1d0e83"
        );
    }
}
