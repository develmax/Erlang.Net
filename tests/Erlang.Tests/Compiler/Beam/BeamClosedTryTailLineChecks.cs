namespace Erlang.Tests;

internal static class BeamClosedTryTailLineChecks
{
    internal const string TestName = "compiler/beam/omits-local-tail-line-after-a-dominating-try-end";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_closed_try_tail_line).
            -export([probe/0, tail/1, protected/1, independent/2]).

            tail(X) ->
                V = try value(X) catch throw:E -> E end,
                finish(V).
            protected(X) ->
                try finish(value(X)) catch throw:E -> {caught,E} end.
            independent(X, B) ->
                V = case B of true -> try value(X) catch throw:E -> E end;
                              false -> X end,
                finish(V).
            value({raise,E}) -> throw(E);
            value(X) -> X.
            finish(bad) -> throw(rejected);
            finish(X) -> {ok,X}.

            probe() ->
                {ok,a} = tail(a), {ok,b} = tail({raise,b}), rejected = (catch tail(bad)),
                {caught,b} = protected({raise,b}), {caught,rejected} = protected(bad),
                {ok,c} = independent({raise,c},true), {ok,{raise,c}} = independent({raise,c},false),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_closed_try_tail_line",
            source,
            "2774a90768d071e1da7287de8006aac3014130229829eb827d9b29e8b43bfe13"
        );
    }
}
