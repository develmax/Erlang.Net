namespace Erlang.Tests;

internal static class BeamRetainedCheckedEntryFrameOrderChecks
{
    internal const string TestName = "compiler/beam/orders-retained-checked-entry-frame-slots";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_retained_checked_entry_frame_order).
            -export([probe/0, retained/3, selector/3]).

            retained({tag,A,B}=T,P,Q) -> V = id(B), {V,A,T,P,Q};
            retained(T,P,Q) -> {T,id(P),Q}.
            selector({tag,A,B}, P, Q) ->
                case id(P) of A -> {B,Q,P}; _ -> {A,Q,B,P} end.
            id(X) -> X.

            probe() ->
                T = {tag,a,b}, {b,a,T,p,q} = retained(T,p,q), {other,p,q} = retained(other,p,q),
                {b,q,a} = selector(T,a,q), {a,q,b,p} = selector(T,p,q),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_retained_checked_entry_frame_order",
            source,
            "168df642b13f36bf5dccf284a17561095eb46e15dee6568307594dd31918e62f"
        );
    }
}
