namespace Erlang.Tests;

internal static class BeamClearedTokenFrameSlotChecks
{
    internal const string TestName = "compiler/beam/reuses-a-cleared-frame-slot-for-a-checked-token";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_cleared_token_frame_slot).
            -export([probe/0, read/2, retained/2]).

            read(Previous, T) ->
                discard(Previous),
                case T of {token,V} -> use(V); _ -> reject end.
            retained(Previous, T) ->
                discard(Previous),
                case T of {token,V} -> {use(V),Previous}; _ -> {bad,T,Previous} end.
            discard(V) -> put(previous,V).
            use(V) -> {token,V}.

            probe() ->
                {token,new} = read(old,{token,new}), old = get(previous),
                reject = read(early,{other,v}), early = get(previous),
                {{token,new},saved} = retained(saved,{token,new}),
                {bad,invalid,current} = retained(current,invalid), current = erase(previous),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_cleared_token_frame_slot",
            source,
            "8c089459f84ef7495545c5dd432c4744697350cd85d3e9922f9d909658be980e"
        );
    }
}
