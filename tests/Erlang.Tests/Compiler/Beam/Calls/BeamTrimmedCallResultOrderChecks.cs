namespace Erlang.Tests;

internal static class BeamTrimmedCallResultOrderChecks
{
    internal const string TestName = "compiler/beam/orders-trimmed-call-result-arguments";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_trimmed_call_result_order).
            -export([probe/0, first/2, last/2, duplicate/2, overwrite/2, guarded/2]).

            first(X,Y) -> Z = id(X), call(literal,Y,Z).
            last(X,Y) -> Z = id(X), call(Z,Y,literal).
            duplicate(X,Y) -> Z = id(X), call(Z,Y,Z).
            overwrite(X,Y) -> Z = id(X), call(id(Y),Y,Z).
            guarded(X,Y) ->
                case id(X) of {ok,Z} -> call(Y,Z,literal); Other -> {Other,X,Y} end.
            call(A,B,C) -> {A,B,C}.
            id(X) -> X.

            probe() ->
                {literal,y,x} = first(x,y), {x,y,literal} = last(x,y),
                {x,y,x} = duplicate(x,y), {y,y,x} = overwrite(x,y),
                {y,x,literal} = guarded({ok,x},y), {no,no,y} = guarded(no,y),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_trimmed_call_result_order",
            source,
            "ab7f6e1753b7e990df94a33b66c2878acece950fef38c08303a2f8d80024ee55"
        );
    }
}
