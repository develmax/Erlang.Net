namespace Erlang.Tests;

internal static class BeamCaughtTailArgumentsChecks
{
    internal const string TestName = "compiler/beam/forwards-caught-value-to-shared-tail-arguments";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_caught_tail_arguments).
            -export([probe/0, relay/2, observed/2]).

            relay(Receiver, X) ->
                Value = try produce(X) catch throw:R -> R; exit:R -> {failed,R} end,
                deliver(Receiver,Value).
            observed(Receiver, X) ->
                Value = try produce(X) catch C:R:Trace -> {C,R,is_list(Trace)} end,
                {X,deliver(Receiver,Value)}.
            produce({throw,R}) -> throw(R);
            produce({exit,R}) -> exit(R);
            produce(X) -> X.
            deliver(To,V) -> {To,V}.

            probe() ->
                {a,ok} = relay(a,ok), {b,t} = relay(b,{throw,t}),
                {c,{failed,e}} = relay(c,{exit,e}),
                {{throw,x},{d,{throw,x,true}}} = observed(d,{throw,x}),
                {p,{d,p}} = observed(d,p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_caught_tail_arguments",
            source,
            "630c864b555894202b34db3a75c05a62e7bd9409f59a8a31ce8cf17430d2e570"
        );
    }
}
