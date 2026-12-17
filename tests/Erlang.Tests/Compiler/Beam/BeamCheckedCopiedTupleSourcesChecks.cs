namespace Erlang.Tests;

internal static class BeamCheckedCopiedTupleSourcesChecks
{
    internal const string TestName = "compiler/beam/prefers-live-x-in-copied-tuple-check-and-projection";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_checked_copied_tuple_sources).
            -export([probe/0, pick/2, replace/2, keep/1]).

            pick(T, X) ->
                case T of {ok,V} -> {V,id(X),T}; _ -> {T,X} end.
            replace(T, X) ->
                Y = id(X),
                case Y of {ok,V} -> {T,V}; _ -> {T,Y} end.
            keep({ok,V}=T) -> {id(V),T};
            keep(T) -> T.
            id(X) -> X.

            probe() ->
                {a,b,{ok,a}} = pick({ok,a},b), {no,b} = pick(no,b),
                {{ok,a},b} = replace({ok,a},{ok,b}), {{ok,a},c} = replace({ok,a},c),
                {x,{ok,x}} = keep({ok,x}), no = keep(no),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_copied_tuple_sources",
            source,
            "f4804f3e00bef698418557c23f43ec9579b87b20657ab58e7e56475f3ec45c4a"
        );
    }
}
