namespace Erlang.Tests;

internal static class BeamNestedRecordUpdateRelayChecks
{
    internal const string TestName = "compiler/beam/forwards-nested-record-update-between-owned-registers";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_nested_record_update_relay).
            -export([probe/0, relay/2, keep/2, join/3]).

            -record(inner,{n}).
            -record(outer,{data}).
            relay(R,V) ->
                I = R#outer.data, R#outer{data=I#inner{n=V}}.
            keep(R,V) -> {relay(R,V),R}.
            join(R,V,B) ->
                I = R#outer.data, J = case B of true -> I#inner{n=V}; false -> I end,
                R#outer{data=J}.

            probe() ->
                R = {outer,{inner,old}}, N = {outer,{inner,new}},
                N = relay(R,new), {N,R} = keep(R,new), N = join(R,new,true), R = join(R,new,false),
                {'EXIT',{{badrecord,invalid},_}} = (catch relay({outer,invalid},new)),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_nested_record_update_relay",
            source,
            "83e8015b75bc55ebbd0459ed19b2c4d10ea132040b7a0c934968406eb6407129"
        );
    }
}
