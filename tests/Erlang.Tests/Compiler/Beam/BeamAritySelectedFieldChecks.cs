namespace Erlang.Tests;

internal static class BeamAritySelectedFieldChecks
{
    internal const string TestName = "compiler/beam/shares-a-tuple-field-across-tag-arms";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_arity_selected_field).
            -export([probe/0, dispatch/1, preserve/1]).

            dispatch({left,V}) -> {V,left};
            dispatch({right,V}) -> {V,right};
            dispatch(_) -> miss.
            preserve({left,V}) -> V;
            preserve({right,V}) -> V;
            preserve(T) -> {miss,T}.

            probe() ->
                {x,left} = dispatch({left,x}), {y,right} = dispatch({right,y}),
                miss = dispatch({right}), miss = dispatch(other),
                z = preserve({left,z}), {miss,{wrong,y}} = preserve({wrong,y}),
                {miss,empty} = preserve(empty),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_arity_selected_field",
            source,
            "0eb0cb13a6c50003544bdcc67c6562cb85d8e10bc1329c52a55b0089d3d6b4d5"
        );
    }
}
