namespace Erlang.Tests;

internal static class BeamCheckedMapTupleFieldsChecks
{
    internal const string TestName = "compiler/beam/coalesces-map-fields-through-a-checked-tuple-pattern";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_checked_map_tuple_fields).
            -export([probe/0, fields/1, retain/2]).

            fields(#{first := {ok,A}, second := B}) -> {B,A};
            fields(_) -> no.
            retain(#{first := {ok,A}, second := B}, X) -> {id(A),B,X};
            retain(M, X) -> {X,M}.
            id(X) -> X.

            probe() ->
                M = #{first=>{ok,a},second=>b}, {b,a} = fields(M),
                no = fields(#{first=>{ok,a}}), no = fields(M#{first:={bad,a}}),
                no = fields([]), {a,b,saved} = retain(M,saved),
                {saved,#{second:=b}} = retain(#{second=>b},saved), {x,invalid} = retain(invalid,x),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_checked_map_tuple_fields",
            source,
            "b9bd38b80ecba3c4bdf87dd8d4d61d622e3b563c9e3b00cf1fdec69ca5582b8e"
        );
    }
}
