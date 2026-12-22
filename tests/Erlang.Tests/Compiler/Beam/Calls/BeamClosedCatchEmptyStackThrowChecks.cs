namespace Erlang.Tests;

internal static class BeamClosedCatchEmptyStackThrowChecks
{
    internal const string TestName = "compiler/beam/tails-an-empty-stack-throw-after-the-catch-closes";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_closed_catch_empty_stack_throw).
            -export([probe/0, closed/1, nested/1, trace/1, bypass/1]).

            closed(X) -> Y = catch produce(X), throw({done,Y}).
            nested(X) -> catch throw({done,produce(X)}).
            trace(X) -> try produce(X) catch throw:R:St -> {R,is_list(St)} end.
            bypass(skip) -> skip;
            bypass(X) -> closed(X).
            produce({fail,R}) -> throw(R);
            produce(X) -> X.

            probe() ->
                {done,x} = (catch closed(x)), {done,oops} = (catch closed({fail,oops})),
                oops = nested({fail,oops}), {done,ok} = nested(ok),
                {oops,true} = trace({fail,oops}), skip = bypass(skip), {done,v} = (catch bypass(v)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_closed_catch_empty_stack_throw",
            source,
            "b1cde9efdce83407ad2eec367b1a8f8282210b2df93f263359670937292f6d57"
        );
    }
}
