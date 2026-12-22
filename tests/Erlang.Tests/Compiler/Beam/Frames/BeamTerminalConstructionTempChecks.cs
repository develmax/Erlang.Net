namespace Erlang.Tests;

internal static class BeamTerminalConstructionTempChecks
{
    internal const string TestName = "compiler/beam/keeps-terminal-construction-intermediates-in-x";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_terminal_construction_temp).
            -export([probe/0, build/3, kept/3, changed/3]).

            build(A,B,T) -> V = {A,B}, [{pair,V}|T].
            kept(A,B,T) -> V = {A,B}, {[{pair,V}|T],V,A}.
            changed(A,B,T) -> V = {A,B}, R = id(V), [{pair,R},V|T].
            id(V) -> {result,V}.

            probe() ->
                T = {a,b}, [{pair,T}|t] = build(a,b,t), {[{pair,T}|t],T,a} = kept(a,b,t),
                [{pair,{result,T}},T|t] = changed(a,b,t),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_terminal_construction_temp",
            source,
            "544b9b003f841d762381b70dec254c41b72e4f24985fce558e4d3630ef8c997c"
        );
    }
}
