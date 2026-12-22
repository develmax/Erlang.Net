namespace Erlang.Tests;

internal static class BeamKnownKeyFindReturnChecks
{
    internal const string TestName = "compiler/beam/partitions-keyfind-tuple-before-false-with-bound-key";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_known_key_find_return).
            -export([probe/0, lookup/2, saved/2, other/2]).

            lookup(Key,List) ->
                case lists:keyfind(Key,1,List) of
                    {Key,V} -> {found,V};
                    false -> missing;
                    T -> {other,T}
                end.
            saved(Key,L) -> R = lists:keyfind(Key,1,L), {R,Key,L}.
            other(Key,L) ->
                case lists:keyfind(Key,2,L) of {A,Key} -> A; false -> no; T -> T end.

            probe() ->
                L = [{x,a},{y,b}], {found,b} = lookup(y,L), missing = lookup(z,L),
                {other,{1.0,v}} = lookup(1,[{1.0,v}]), {other,{x,a,b}} = lookup(x,[{x,a,b}]),
                {{x,a},x,L} = saved(x,L), x = other(a,L), no = other(c,L),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_known_key_find_return",
            source,
            "4f4fddefeaca93d7958d925828f739b39fc04d6fc50b069a18ca9322318a2a0b"
        );
    }
}
