namespace Erlang.Tests;

internal static class BeamCheckedFramePeepholeChecks
{
    internal const string FallthroughTestName = "compiler/beam/shares-physical-fallthrough-return";
    internal const string HeapTestName = "compiler/beam/folds-heap-through-checked-entry-projection";

    internal static async Task Fallthrough()
    {
        const string source = """
            -module(beam_checked_frame_peephole).
            -export([probe/0, fall/2, line/2, barrier/2]).

            fall(X,B) -> case B of true -> id(X); false -> X end.
            line(X,B) -> case B of true -> id(X); false -> element(1,X) end.
            barrier(X,B) ->
                R = case B of true -> id(X); false -> X end, put(observed,R), R.
            id(X) -> X.

            probe() ->
                x = fall(x,true), x = fall(x,false), {a} = line({a},true), a = line({a},false),
                {'EXIT',{badarg,_}} = (catch line(no,false)), q = barrier(q,false), q = erase(observed),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_frame_peephole",
            source,
            "551f13dfaa76522c2c839dff1bfc1e37bad3b5cb5a4d21bc846ea63aa3282b82"
        );
    }

    internal static async Task Heap()
    {
        const string source = """
            -module(beam_checked_frame_peephole_heap).
            -export([probe/0, checked/2, duplicate/2, maps/2, barrier/2]).

            checked({tag,X,Y},P) -> {id(P),[Y,X]};
            checked(T,P) -> {T,P}.
            duplicate({tag,X,Y},P) -> {id(P),[X,X,Y]}.
            maps(#{key:=V},P) -> {id(P),[V,P]};
            maps(T,P) -> {P,T}.
            barrier({tag,X,Y},P) -> L = [Y,X], Q = id(P), [L,Q].
            id(X) -> X.

            probe() ->
                T = {tag,a,b}, {p,[b,a]} = checked(T,p), {bad,p} = checked(bad,p),
                {p,[a,a,b]} = duplicate(T,p), {p,[v,p]} = maps(#{key=>v},p),
                {p,#{}} = maps(#{},p), [[b,a],p] = barrier(T,p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_frame_peephole_heap",
            source,
            "bce4202b5cbae22899641c627a250061634021e2f680bd512a52e2f4d396d3e3"
        );
    }
}
