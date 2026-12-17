namespace Erlang.Tests;

internal static class BeamClosedStringArmCallRootChecks
{
    internal const string TestName = "compiler/beam/clears-a-frame-root-only-in-the-accepting-string-arm";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_closed_string_arm_call_root).
            -export([probe/0, branch/2, keep/2]).

            branch(Text,P) ->
                case id(Text) of "ok" -> id(accepted); "no" -> {no,P}; _ -> {P,Text} end.
            keep(Text,P) ->
                case id(Text) of "ok" -> {id(accepted),P}; _ -> {no,P} end.
            id(X) -> X.

            probe() ->
                accepted = branch("ok",saved), {no,saved} = branch("no",saved),
                {saved,"ok!"} = branch("ok!",saved),
                {accepted,saved} = keep("ok",saved), {no,saved} = keep("other",saved),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_closed_string_arm_call_root",
            source,
            "a077fbf1321f9c38b5755a0146f220b81a5520f4b5319508fe6d14c5c01d63bf"
        );
    }
}
