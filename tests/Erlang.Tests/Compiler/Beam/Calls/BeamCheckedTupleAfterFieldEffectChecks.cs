namespace Erlang.Tests;

internal static class BeamCheckedTupleAfterFieldEffectChecks
{
    internal const string TestName = "compiler/beam/reuses-a-checked-tuple-after-its-field-is-passed-to-an-effect";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_checked_tuple_after_field_effect).
            -export([probe/0, checked/1, replace/2]).

            checked({tag,A,B}=T) -> effect(A), {B,T};
            checked(T) -> {reject,T}.
            replace({tag,A,_}=T, X) ->
                effect(A), case X of {tag,_,B} -> {B,T}; _ -> {other,T,X} end.
            effect(V) -> put(field,V).

            probe() ->
                T = {tag,a,b}, {b,T} = checked(T), a = erase(field), {reject,no} = checked(no),
                undefined = get(field), {d,T} = replace(T,{tag,c,d}), a = get(field),
                {other,T,{wrong,c,d}} = replace(T,{wrong,c,d}), a = erase(field),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_tuple_after_field_effect",
            source,
            "fca56fbac3fb4440fd6d4e1ff38d0336a86c9439c5e30d4565a6988fef48635c"
        );
    }
}
