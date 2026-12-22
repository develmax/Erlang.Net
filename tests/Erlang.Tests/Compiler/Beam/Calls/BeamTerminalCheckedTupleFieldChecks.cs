namespace Erlang.Tests;

internal static class BeamTerminalCheckedTupleFieldChecks
{
    internal const string TestName = "compiler/beam/reuses-a-checked-tuple-for-its-terminal-field-equality";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_terminal_checked_tuple_field).
            -export([probe/0, equals/2, whole/2, fail/2, build/2]).

            equals({tag,V},P) -> V =:= P;
            equals(_,_) -> false.
            whole({tag,_}=T,P) -> T =:= P;
            whole(_,_) -> false.
            fail({tag,V}=T,P) -> case V =:= P of true -> ok; false -> {reject,T} end.
            build({tag,V}=T,P) -> {[T],V =:= P}.

            probe() ->
                T = {tag,1}, true = equals(T,1), false = equals(T,1.0), false = equals(no,no),
                true = whole(T,T), false = whole(T,1),
                ok = fail(T,1), {reject,T} = fail(T,1.0), {[T],true} = build(T,1),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_terminal_checked_tuple_field",
            source,
            "9dc44ba252b85471000c2d103a18ae6a4ad1304c70a8c26b47200a83777a3d67"
        );
    }
}
