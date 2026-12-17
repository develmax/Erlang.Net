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
            "5e4378ed8ab7d48dd361dabb49d53b25ac5c9bf2d2bf2a485b10ec59d241d629"
        );
    }
}
