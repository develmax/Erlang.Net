namespace Erlang.Tests;

internal static class BeamSavedChoiceFrameChecks
{
    internal const string TestName = "compiler/beam/keeps-a-selected-saved-value-in-its-frame-slot";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_saved_choice_frame).
            -export([probe/0, select/3, saved/3, common/3]).

            select(A,B,Key) -> V = id(A), Q = id(B), case Key of first -> V; second -> Q end.
            saved(A,B,Key) -> V = id(A), Q = case Key of first -> V; _ -> B end, {id(Q),V}.
            common(A,B,Key) -> V = id(A), Q = id(B), R = case Key of first -> V; _ -> Q end, {id(R),V,Q}.
            id(X) -> {r,X}.

            probe() ->
                {r,a} = select(a,b,first), {r,b} = select(a,b,second),
                {{r,{r,a}},{r,a}} = saved(a,b,first), {{r,b},{r,a}} = saved(a,b,second),
                {{r,{r,b}},{r,a},{r,b}} = common(a,b,second),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_saved_choice_frame",
            source,
            "02eaa9d93f19aca9c4350dbd4b8eb4065d8ba599625c7e48519e2c2db22088c6"
        );
    }
}
