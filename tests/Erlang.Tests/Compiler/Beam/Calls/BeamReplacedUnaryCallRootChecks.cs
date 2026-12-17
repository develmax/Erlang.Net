namespace Erlang.Tests;

internal static class BeamReplacedUnaryCallRootChecks
{
    internal const string TestName = "compiler/beam/clears-an-outgoing-unary-root-before-replacing-its-slot";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_replaced_unary_call_root).
            -export([probe/0, replace/2, saved/2, later/2]).

            replace(X,P) -> A = first(X), V = next(A), {V,P}.
            saved(X,P) -> A = first(X), V = next(A), {V,P,A}.
            later(X,P) -> A = first(X), V = next(A), Z = next(P), {V,Z}.
            first(X) -> {a,X}.
            next(A) -> {next,A}.

            probe() ->
                A = {a,x}, {{next,A},p} = replace(x,p),
                {{next,A},p,A} = saved(x,p), {{next,A},{next,p}} = later(x,p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_replaced_unary_call_root",
            source,
            "54949779d8818c81cb7d3cad3bd926df8c8eb4a9b3f10a3d97ca5185d1438154"
        );
    }
}
