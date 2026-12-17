namespace Erlang.Tests;

internal static class BeamRetiredRecordTailSlotChecks
{
    internal const string TestName = "compiler/beam/reuses-a-retired-record-slot-before-partial-trim";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_retired_record_tail_slot).
            -export([probe/0, run/2, retain/2, alternate/2]).

            -record(row,{head,tail}).
            run(#row{head=H,tail=T}, P) -> V = id(H), {id(T),V,P};
            run(R, P) -> {bad,R,P}.
            retain(#row{head=H,tail=T}=R, P) -> {id(H),id(T),P,R}.
            alternate({ok,R}, P) -> run(R,P);
            alternate(X, P) -> {other,X,P}.
            id(X) -> X.

            probe() ->
                R = #row{head=a,tail=b}, {b,a,p} = run(R,p), {bad,no,p} = run(no,p),
                {a,b,p,R} = retain(R,p), {b,a,p} = alternate({ok,R},p), {other,no,p} = alternate(no,p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_retired_record_tail_slot",
            source,
            "9379f203caac9e2dfa92a5c90e994e17b1c0e2af5473d3e558e5a032a64057b1"
        );
    }
}
