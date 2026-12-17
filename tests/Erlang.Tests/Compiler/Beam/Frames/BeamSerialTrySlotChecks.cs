namespace Erlang.Tests;

internal static class BeamSerialTrySlotChecks
{
    internal const string TestName = "compiler/beam/reuses-disjoint-try-tag-stack-slots";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_serial_try_slot).
            -export([probe/0, serial/2, nested/2, live/2]).

            serial(X,Y) ->
                A = try length(X) catch error:_ -> first end,
                B = try element(1,Y) catch error:_ -> second end,
                {A,B}.
            nested(X,Y) ->
                try
                    A = length(X),
                    try {A,element(1,Y)} catch error:_ -> {A,second} end
                catch error:_ -> first end.
            live(X,Y) ->
                A = try length(X) catch C:R -> {C,R} end,
                B = try length(Y) catch D:S -> {D,S} end,
                {A,B,X,Y}.

            probe() ->
                {2,v} = serial([a,b],{v}), {first,second} = serial(no,none),
                first = nested(no,{v}), {0,second} = nested([],bad),
                {{error,badarg},1,none,[x]} = live(none,[x]),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_serial_try_slot",
            source,
            "b4c910cc29bd3acfb2deaba17d9c60e6b27f870ef96d6a89112982086425c897"
        );
    }
}
