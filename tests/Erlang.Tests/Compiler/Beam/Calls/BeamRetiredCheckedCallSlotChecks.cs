namespace Erlang.Tests;

internal static class BeamRetiredCheckedCallSlotChecks
{
    internal const string TestName = "compiler/beam/reuses-a-retired-slot-only-on-the-owned-checked-call-path";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_retired_checked_call_slot).
            -export([probe/0, checked/2, saved/2, cold/2]).

            checked(X,P) ->
                case id(X) of {ok,V} -> {id(V),P}; _ -> {bad,P} end.
            saved(X,P) ->
                case id(X) of {ok,V}=R -> {id(V),R,P,X}; _ -> {bad,P,X} end.
            cold(X,P) ->
                Q = case X of skip -> no; _ -> id(X) end,
                V = case Q of {ok,R} -> id(R); _ -> {X,P} end,
                {V,Q,X}.
            id(V) -> V.

            probe() ->
                T = {ok,x}, {x,p} = checked(T,p), {bad,p} = checked(no,p),
                {x,T,p,T} = saved(T,p), {bad,p,no} = saved(no,p),
                {{skip,p},no,skip} = cold(skip,p), {x,T,T} = cold(T,p),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_retired_checked_call_slot",
            source,
            "e9c3e4dd2da8fe8b22e6d85456d9e189a0ab69755a11655fdba64bd96d88d9e5"
        );
    }
}
