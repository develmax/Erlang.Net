namespace Erlang.Tests;

internal static class BeamProjectedCallArgumentSwapChecks
{
    internal const string TestName = "compiler/beam/swaps-checked-projection-into-two-call-arguments";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_projected_call_argument_swap).
            -export([probe/0, swap/2, keep/2, retained/2]).

            swap({ok,V},X) -> pair(X,V).
            keep({ok,V}=T,X) -> {pair(X,V),T}.
            retained({ok,V},X) -> R = id(X), pair(V,{X,R}).
            pair(A,B) -> {A,B}.
            id(X) -> {next,X}.

            probe() ->
                {x,v} = swap({ok,v},x), {{x,v},{ok,v}} = keep({ok,v},x),
                {v,{x,{next,x}}} = retained({ok,v},x),
                {'EXIT',{function_clause,_}} = (catch swap({error,v},x)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_projected_call_argument_swap",
            source,
            "19b1a97aa42e52aac3bb08b9a9c10ff8e92725e261053f89c2bfc3e13c0953e7"
        );
    }
}
