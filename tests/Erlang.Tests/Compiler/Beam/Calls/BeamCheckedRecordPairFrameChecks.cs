namespace Erlang.Tests;

internal static class BeamCheckedRecordPairFrameChecks
{
    internal const string TestName = "compiler/beam/compacts-locally-owned-checked-record-pair-frame";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_checked_record_pair_frame).
            -export([probe/0, checked/2, shared/2]).

            -record(record,{value}).
            checked(#record{value={A,B}}, P) -> {id(A),B,P};
            checked(#record{value=X}, P) -> {wrong,X,P};
            checked(X, _) -> {not_record,X}.
            shared(#record{value={A,B}}=R, P) -> {id(B),P,R,A};
            shared(R, P) -> {R,id(P)}.
            id(V) -> V.

            probe() ->
                R = #record{value={a,b}}, {a,b,p} = checked(R,p),
                {wrong,x,p} = checked({record,x},p), {not_record,no} = checked(no,p),
                {b,p,R,a} = shared(R,p), {other,p} = shared(other,p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_record_pair_frame",
            source,
            "1912ffc5dcc159de65f4f679de6c1236ed43289f03a320b004f6ec3660f4792b"
        );
    }
}
