namespace Erlang.Tests;

internal static class BeamCheckedConsResultOrderChecks
{
    internal const string TestName = "compiler/beam/prefers-the-checked-cons-result-before-empty-result-copies";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_checked_cons_result_order).
            -export([probe/0, select/1, retained/1]).

            select(X) ->
                case id(X) of [] -> empty; [H|T] -> {H,T}; _ -> other end.
            retained(X) ->
                case id(X) of [] -> {X,empty}; [H|T] -> {X,T,H}; R -> {X,R} end.
            id(X) -> X.

            probe() ->
                {h,t} = select([h|t]), empty = select([]), other = select(no),
                {[],empty} = retained([]), {[h,t],[t],h} = retained([h,t]), {no,no} = retained(no),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_cons_result_order",
            source,
            "a5beb6a4508391697d0609dcf5e7b37f1149ec747eb64dcddc8161b28ea0eef7"
        );
    }
}
