namespace Erlang.Tests;

internal static class BeamClearedUnaryCallResultChecks
{
    internal const string TestName = "compiler/beam/forwards-call-result-through-single-use-unary-bif";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_cleared_unary_call_result).
            -export([probe/0, size_of/1, retained/1, guarded/1, retry/1]).

            size_of(T) -> V = id(T), length(V).
            retained(T) -> V = id(T), {length(V),V}.
            guarded(T) -> V = id(T), if length(V) > 1 -> many; true -> other end.
            retry(T) -> V = id(T), try length(V) catch error:badarg -> {bad,V} end.
            id(X) -> X.

            probe() ->
                2 = size_of([x,y]), {1,[x]} = retained([x]), many = guarded([x,y]),
                other = guarded(no), {bad,no} = retry(no), {'EXIT',{badarg,_}} = (catch size_of(not_list)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_cleared_unary_call_result",
            source,
            "56e29eba46c5a93ca93cb4f971a82170f138700b2df2611223ad60caaba604dc"
        );
    }
}
