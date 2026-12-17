namespace Erlang.Tests;

internal static class BeamProjectedCallArgumentCopyChecks
{
    internal const string TestName = "compiler/beam/keeps-projection-before-ordinary-argument-copies";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_projected_call_argument_copy).
            -export([probe/0, copy/3, repeated/3, keep/3]).

            copy({tag,A},B,C) -> use(B,A,C).
            repeated({tag,A},B,C) -> use(C,{A,B},A).
            keep({tag,A}=T,B,C) -> {use(B,A,C),T}.
            use(A,B,C) -> {A,B,C}.

            probe() ->
                T = {tag,a}, {b,a,c} = copy(T,b,c), {c,{a,b},a} = repeated(T,b,c),
                {{b,a,c},T} = keep(T,b,c), {'EXIT',{function_clause,_}} = (catch copy(invalid,b,c)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_projected_call_argument_copy",
            source,
            "89ec4a726db9ca6feefb38642d60898b4268086affce87b8493c4031b96100c0"
        );
    }
}
