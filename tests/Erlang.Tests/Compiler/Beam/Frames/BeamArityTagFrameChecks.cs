namespace Erlang.Tests;

internal static class BeamArityTagFrameChecks
{
    internal const string TestName = "compiler/beam/checks-an-arity-arm-tag-before-its-frame";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_arity_tag_frame).
            -export([probe/0, pick/2, retained/2]).

            pick({first,A},P) -> {id(A),P};
            pick({second,A,B},P) -> {id(B),A,P};
            pick(T,P) -> {miss,T,P}.
            retained({first,A}=T,P) -> {id(A),T,P};
            retained(T,P) -> {T,P}.
            id(X) -> X.

            probe() ->
                {a,p} = pick({first,a},p), {b,a,p} = pick({second,a,b},p),
                {miss,{wrong,a},p} = pick({wrong,a},p), {miss,{second,a},p} = pick({second,a},p),
                {a,{first,a},p} = retained({first,a},p), {x,p} = retained(x,p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_arity_tag_frame",
            source,
            "d5030989b9d6932809255d2077596a7bad2397cb8faae0c821c3e1b6f60529b7"
        );
    }
}
