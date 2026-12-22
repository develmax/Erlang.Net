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
            "01c845fdc5c70cbd6500c0282acc6df09da4644e3a80eb795f2934ddc0a7b3c5"
        );
    }
}
