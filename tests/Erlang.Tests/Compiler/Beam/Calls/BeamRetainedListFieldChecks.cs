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
            "3f985e99b083d128a9e875751db7d96877de0820e10718f7685268ad60c9f9c3"
        );
    }
}
