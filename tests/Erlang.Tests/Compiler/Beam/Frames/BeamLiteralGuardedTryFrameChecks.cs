namespace Erlang.Tests;

internal static class BeamLiteralGuardedTryFrameChecks
{
    internal const string TestName = "compiler/beam/places-independent-protected-frames-after-literal-entry-guard";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_literal_guarded_try_frame).
            -export([probe/0, route/2, saved/2]).

            route(hot,X) -> try length(X) catch error:badarg -> hot_error end;
            route(cold,X) -> try element(1,X) catch error:badarg -> cold_error end;
            route(T,X) -> {T,X}.
            saved(Mode,X) ->
                V = case Mode of
                    hot -> try length(X) catch error:_ -> X end;
                    cold -> try element(1,X) catch error:_ -> Mode end
                end,
                {V,Mode,X}.

            probe() ->
                2 = route(hot,[a,b]), hot_error = route(hot,no),
                v = route(cold,{v}), cold_error = route(cold,[]), {other,z} = route(other,z),
                {no,hot,no} = saved(hot,no), {cold,cold,no} = saved(cold,no),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_literal_guarded_try_frame",
            source,
            "0688475cf101bb5ff8d8c6329f8b87451b56b7352d71eac4016341592cfba048"
        );
    }
}
