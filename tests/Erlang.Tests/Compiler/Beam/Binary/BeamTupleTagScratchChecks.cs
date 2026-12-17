namespace Erlang.Tests;

internal static class BeamTupleTagScratchChecks
{
    internal const string TestName = "compiler/beam/keeps-a-tuple-in-its-entry-register-during-a-tag-test";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_tuple_tag_scratch).
            -export([probe/0, check/1, saved/1, failed/1]).

            check({tag,V}) -> V;
            check(_) -> no.
            saved({tag,V}=T) -> {V,T};
            saved(T) -> {other,T}.
            failed({Key,V}=T) -> case Key of tag -> {T,V}; _ -> {bad,Key} end;
            failed(_) -> invalid.

            probe() ->
                a = check({tag,a}), no = check({bad,a}), no = check({tag}),
                T = {tag,v}, {v,T} = saved(T), {other,x} = saved(x),
                {T,v} = failed(T), {bad,b} = failed({b,v}), invalid = failed(no),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_tuple_tag_scratch",
            source,
            "a62d4dc6c8b5e32a8380fd8284f968f5fbb74c52b378223ed05cfb868930ca4d"
        );
    }
}
