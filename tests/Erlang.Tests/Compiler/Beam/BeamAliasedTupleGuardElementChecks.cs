namespace Erlang.Tests;

internal static class BeamAliasedTupleGuardElementChecks
{
    internal const string TestName = "compiler/beam/projects-elements-from-the-checked-guard-carrier";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_aliased_tuple_guard_element).
            -export([probe/0, sum/1, outside/1, other/2, changed/1]).

            sum(T) when is_tuple(T), tuple_size(T) =:= 2,
                        element(1,T) + element(2,T) > 0 -> positive;
            sum(_) -> no.
            outside(T) when is_tuple(T), tuple_size(T) =:= 2, element(3,T) > 0 -> bad;
            outside(_) -> no.
            other({_,_}, U) when element(2,U) =:= yes -> yes;
            other(_, _) -> no.
            changed({A,_}) when element(2,A) =:= yes -> yes;
            changed(_) -> no.

            probe() ->
                positive = sum({2,3}), no = sum({2,-2}), no = sum({a,b}), no = sum(false),
                no = outside({1,2}), no = other({a,yes}, bad),
                yes = other({a,b}, {x,yes}), no = changed({x,yes}), yes = changed({{a,yes},no}),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_aliased_tuple_guard_element",
            source,
            "16bda58297fbccdb26400ac1a4a44a36d98d69295a3a0274e6b6375ec9683984"
        );
    }
}
