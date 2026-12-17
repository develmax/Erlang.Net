namespace Erlang.Tests;

internal static class BeamConsumedTaggedCallArgumentsChecks
{
    internal const string TestName = "compiler/beam/clears-dead-y-arguments-after-their-last-stack-reads";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_consumed_tagged_call_arguments).
            -export([probe/0, call/2, retained/2, shared/2]).

            call({tag,A,B},X) -> V = id(X), finish(V,B,A).
            retained({tag,A,B}=T,X) -> V = id(X), {finish(V,B,A),T,A}.
            shared(T,X) ->
                {A,B} = case T of {tag,P,Q} -> {P,Q}; {P,Q} -> {Q,P} end,
                finish(id(X),B,A).
            id(V) -> V.
            finish(A,B,C) -> {A,B,C}.

            probe() ->
                T = {tag,a,b}, {x,b,a} = call(T,x), {{x,b,a},T,a} = retained(T,x),
                {x,b,a} = shared(T,x), {x,a,b} = shared({a,b},x),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_consumed_tagged_call_arguments",
            source,
            "f2183bb45bc56d42785ace8f66b8ed136d57c571099f0c107e34768af53d200e"
        );
    }
}
