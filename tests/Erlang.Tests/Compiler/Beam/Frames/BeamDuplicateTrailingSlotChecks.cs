namespace Erlang.Tests;

internal static class BeamDuplicateTrailingSlotChecks
{
    internal const string TestName = "compiler/beam/removes-trailing-duplicate-call-slot";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_duplicate_trailing_slot).
            -export([probe/0, alias/2, nested/2, tail/2]).

            alias(X,Y) -> A = X, B = id(Y), {X,B,A}.
            nested(X,Y) -> V = id(X), A = V, {id(Y),V,A,X}.
            tail(X,Y) -> V = id(X), call(V,Y,V).
            call(A,B,C) -> {A,B,C}.
            id(X) -> {r,X}.

            probe() ->
                {x,{r,y},x} = alias(x,y), {{r,y},{r,x},{r,x},x} = nested(x,y),
                {{r,x},y,{r,x}} = tail(x,y),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_duplicate_trailing_slot",
            source,
            "207cbddd7ff04d3eb9b441cda3678065111fc2e9da6477b743eb3f4a8f98b1fe"
        );
    }
}
