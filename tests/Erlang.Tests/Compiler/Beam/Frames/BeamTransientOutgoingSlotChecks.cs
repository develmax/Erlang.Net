namespace Erlang.Tests;

internal static class BeamTransientOutgoingSlotChecks
{
    internal const string TestName = "compiler/beam/compacts-fully-transient-outgoing-slots";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_transient_outgoing_slot).
            -export([probe/0, out/3, duplicate/3, heap/3, check/2]).

            out(A,B,C) -> join(C,B,A).
            duplicate(A,B,C) -> join(A,{B,C},A).
            heap(A,B,C) -> join([A,B],C,{B,A}).
            check({tag,A,B},P) when is_atom(A),is_integer(B) -> join(P,B,A);
            check(T,P) -> {reject,T,P}.
            join(A,B,C) -> {A,B,C}.

            probe() ->
                {c,b,a} = out(a,b,c), {a,{b,c},a} = duplicate(a,b,c),
                {[a,b],c,{b,a}} = heap(a,b,c), {p,2,a} = check({tag,a,2},p),
                {reject,{tag,a,no},p} = check({tag,a,no},p), {reject,no,p} = check(no,p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_transient_outgoing_slot",
            source,
            "8bc264b1bdb7b77f069221859f6af3e5f3f069246d129632b0b35761078032a9"
        );
    }
}
