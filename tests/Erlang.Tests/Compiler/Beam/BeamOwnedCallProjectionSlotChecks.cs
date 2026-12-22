namespace Erlang.Tests;

internal static class BeamOwnedCallProjectionSlotChecks
{
    internal const string TestName = "compiler/beam/removes-a-call-projection-slot-before-owned-trims";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_owned_call_projection_slot).
            -export([probe/0, take/2, keep/2, test/2, construct/2, relay/2]).

            take({tag,A,B}, P) -> finish(id(A),B,P);
            take(T, P) -> {bad,T,P}.
            keep({tag,A,B}=T, P) -> finish(id(A),B,{T,P}).
            test({tag,A,B}=T, P) ->
                V = id(A),
                case V of P -> finish(B,V,P); _ -> {T,V} end;
            test(T, _) -> {reject,T}.
            construct({tag,H,T}, P) -> finish(id(H),[H|T],P).
            relay({state,[H|T]}, P) -> {id(H),T,P};
            relay(S, P) -> {S,P}.
            finish(A,B,C) -> {A,B,C}.
            id(X) -> X.

            probe() ->
                T = {tag,a,b}, {a,b,c} = take(T,c), {bad,no,c} = take(no,c),
                {a,b,{T,c}} = keep(T,c), {b,a,a} = test(T,a), {T,a} = test(T,c),
                {reject,other} = test(other,x), {a,[a|b],p} = construct(T,p),
                {a,[b],p} = relay({state,[a,b]},p), {{state,[]},p} = relay({state,[]},p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_owned_call_projection_slot",
            source,
            "20a6162e1c6477ca43c69c4a89dadc27fd5302528c1e3350ff09c57a520ac70f"
        );
    }
}
