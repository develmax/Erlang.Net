namespace Erlang.Tests;

internal static class BeamTerminalPairListRootsChecks
{
    internal const string TestName = "compiler/beam/roots-terminal-list-tail-before-returned-pair-fields";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_terminal_pair_list_roots).
            -export([probe/0, list/2, retained/2, dependent/2]).

            list(X,T) -> {A,B} = pair(X), [B,A|T].
            retained(X,T) -> {A,B}=P = pair(X), {[A,B|T],P,T,X}.
            dependent(X,T) -> {A,B} = pair(X), [[B|T],A,B|T].
            pair(X) -> {key,X}.

            probe() ->
                [x,key|t] = list(x,t), {[key,x|t],{key,x},t,x} = retained(x,t),
                [[x|t],key,x|t] = dependent(x,t),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_terminal_pair_list_roots",
            source,
            "3d7979876e2a4c05aff2309c34211d61698baf130f5124eade3a1d5cdbbdd90f"
        );
    }
}
