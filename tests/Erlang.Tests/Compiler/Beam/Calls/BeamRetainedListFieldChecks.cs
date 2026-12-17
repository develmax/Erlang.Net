namespace Erlang.Tests;

internal static class BeamRetainedListFieldChecks
{
    internal const string TestName = "compiler/beam/sinks-a-retained-tuple-field-past-a-recursive-list-call";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_retained_list_field).
            -export([probe/0, fields/1, kept/1]).

            fields([{tag,V}|T]) -> [V|fields(T)];
            fields([]) -> [].
            kept([{tag,V}=H|T]) -> [{H,V}|kept(T)];
            kept([]) -> [].

            probe() ->
                [a,b] = fields([{tag,a},{tag,b}]), [] = fields([]),
                [{{tag,a},a}] = kept([{tag,a}]),
                {'EXIT',{function_clause,_}} = (catch fields([{tag,a},bad])),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_retained_list_field",
            source,
            "1f65c14151d616b140233140c60285af654a2cae2b13dbed395658476ca11c67"
        );
    }
}
