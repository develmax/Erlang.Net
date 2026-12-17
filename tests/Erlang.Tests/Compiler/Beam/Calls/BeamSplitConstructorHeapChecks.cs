namespace Erlang.Tests;

internal static class BeamSplitConstructorHeapChecks
{
    internal const string TestName = "compiler/beam/coalesces-heap-reservations-across-pure-constructor-spill";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_split_constructor_heap).
            -export([probe/0, build/3, observe/3, barrier/3]).

            build(A,B,C) -> L = [A|B], {C,[L,C]}.
            observe(A,B,C) -> L = [A|B], {L,[L,C],B}.
            barrier(A,B,C) -> L = [A|B], V = id(C), {L,[V|L],B}.
            id(X) -> X.

            probe() ->
                {c,[[a|b],c]} = build(a,b,c), {[a|b],[[a|b],c],b} = observe(a,b,c),
                {[a|b],[c,a|b],b} = barrier(a,b,c),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_split_constructor_heap",
            source,
            "88c97610f0845c046f3dfe084d23a4a8c32569d0392f0883c38c169e21e34b99"
        );
    }
}
