namespace Erlang.Tests;

internal static class BeamProjectedEntryCallArgumentChecks
{
    internal const string TestName = "compiler/beam/keeps-a-projected-call-argument-in-its-original-register";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_projected_entry_call_argument).
            -export([probe/0, call/3, alternate/3]).

            call(A,{ok,V},B) -> use(A,V,B);
            call(A,T,B) -> {bad,A,T,B}.
            alternate(A,{ok,V}=T,B) -> {use(A,V,B),T};
            alternate(A,T,B) -> use(A,B,T).
            use(A,B,C) -> {A,B,C}.

            probe() ->
                {a,v,b} = call(a,{ok,v},b), {bad,a,bad,b} = call(a,bad,b),
                {{a,v,b},{ok,v}} = alternate(a,{ok,v},b), {a,b,bad} = alternate(a,bad,b),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_projected_entry_call_argument",
            source,
            "2f87c788dff228860d44f5b1013567125ff5516e8868e1b2303cdb5c19657f17"
        );
    }
}
