namespace Erlang.Tests;

internal static class BeamCopiedListInputsChecks
{
    internal const string TestName = "compiler/beam/prefers-copied-list-inputs-in-x";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_copied_list_inputs).
            -export([probe/0, copy/2, retained/2, changed/2]).

            copy(A,B) -> L = [A|B], {id(L),A}.
            retained(A,B) -> L = [A|B], {id([L,A]),A,B,L}.
            changed(A,B) -> V = id(B), L = [V|A], {L,A,B}.
            id(X) -> X.

            probe() ->
                {[a|b],a} = copy(a,b), {[[a|b],a],a,b,[a|b]} = retained(a,b),
                {[b|a],a,b} = changed(a,b),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_copied_list_inputs",
            source,
            "94dc0befeeef0102ae0cd253b9c074e68202f32eac297baa2d06696059f64746"
        );
    }
}
