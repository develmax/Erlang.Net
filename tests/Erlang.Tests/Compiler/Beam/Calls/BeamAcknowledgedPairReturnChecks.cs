namespace Erlang.Tests;

internal static class BeamAcknowledgedPairReturnChecks
{
    internal const string TestName = "compiler/beam/shares-the-rejections-of-an-acknowledged-pair";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_acknowledged_pair_return).
            -export([probe/0, ack/1, split/2]).

            ack({ack,{A,B}}) -> {B,A};
            ack(_) -> rejected.
            split({ack,{A,B}}, true) -> {A,B};
            split({ack,V}, false) -> V;
            split(X,_) -> {rejected,X}.

            probe() ->
                {y,x} = ack({ack,{x,y}}), rejected = ack({ack,{x}}),
                rejected = ack({no,{x,y}}), rejected = ack(no),
                {x,y} = split({ack,{x,y}},true), x = split({ack,x},false),
                {rejected,{ack,x}} = split({ack,x},true),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_acknowledged_pair_return",
            source,
            "15326771639247cb9ffa858e85cbc9042ed4ca3c8217430d36cf71ed7cd32e36"
        );
    }
}
