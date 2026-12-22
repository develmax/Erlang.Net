namespace Erlang.Tests;

internal static class BeamDeferredConstructionFieldChecks
{
    internal const string TestName = "compiler/beam/reprojects-a-retained-construction-field-after-a-call";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_deferred_construction_field).
            -export([probe/0, after_call/2, keep/2, swap/2]).

            after_call({A,B}=T, X) -> R = id(X), {T,[B,A,R]}.
            keep({A,B}=T, X) -> R = id({X,B}), {T,[B,A,R]}.
            swap({A,B}, X) -> R = id(X), {B,[R,B,A]}.
            id(V) -> V.

            probe() ->
                T = {a,b}, {T,[b,a,x]} = after_call(T,x), {T,[b,a,{x,b}]} = keep(T,x),
                {b,[x,b,a]} = swap(T,x),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_deferred_construction_field",
            source,
            "6d8ecedc49f6ab03bd49c438729930633ba5d19b85656adee2912271cacef857"
        );
    }
}
