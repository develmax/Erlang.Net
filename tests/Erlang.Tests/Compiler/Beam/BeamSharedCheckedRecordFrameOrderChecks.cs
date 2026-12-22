namespace Erlang.Tests;

internal static class BeamSharedCheckedRecordFrameOrderChecks
{
    internal const string TestName = "compiler/beam/orders-shared-record-roots-by-ssa-field-identity";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_shared_checked_record_frame_order).
            -export([probe/0, save/2, shared/2]).

            -record(r,{a,b,c}).
            save(#r{a=A,b=B,c=C}=R, X) -> {id(B),A,C,X,R};
            save(T,X) -> {other,T,X}.
            shared(#r{a=A,b=B,c=C}, X) ->
                V = case X of a -> id(A); b -> id(B); _ -> id(C) end,
                {V,B,A,C}.
            id(X) -> X.

            probe() ->
                R = #r{a=1,b=2,c=3}, {2,1,3,x,R} = save(R,x),
                {other,{r,1,2},x} = save({r,1,2},x),
                {1,2,1,3} = shared(R,a), {2,2,1,3} = shared(R,b), {3,2,1,3} = shared(R,c),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_shared_checked_record_frame_order",
            source,
            "0f5a69d2c4b421ffb3cbf2689efb4e4e2d2223949edf0fca15d5032a8509e0e7"
        );
    }
}
