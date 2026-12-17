namespace Erlang.Tests;

internal static class BeamRetainedTrimSiblingFramesChecks
{
    internal const string TestName = "compiler/beam/compacts-single-retained-trim-beside-full-frame-branch";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_retained_trim_sibling_frames).
            -export([probe/0, split/3, joined/3]).

            split(T,X,B) ->
                V = id(T),
                case B of true -> {id(V),X}; false -> {id(X),T,V} end.
            joined(T,X,B) ->
                V = id(T),
                A = case B of true -> id(V); false -> id(X) end,
                {A,V,T,X}.
            id(X) -> X.

            probe() ->
                {t,x} = split(t,x,true), {x,t,t} = split(t,x,false),
                {t,t,t,x} = joined(t,x,true), {x,t,t,x} = joined(t,x,false),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_retained_trim_sibling_frames",
            source,
            "538a0c8b417f030d206de21f5bfc11b4079e9de579fc6c80492e844769b1a898"
        );
    }
}
