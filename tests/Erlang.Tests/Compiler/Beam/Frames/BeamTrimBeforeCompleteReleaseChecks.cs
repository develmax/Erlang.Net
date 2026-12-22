namespace Erlang.Tests;

internal static class BeamTrimBeforeCompleteReleaseChecks
{
    internal const string TestName = "compiler/beam/relocates-live-roots-before-a-complete-frame-release";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_trim_before_complete_release).
            -export([probe/0, release/3, partial/3, between/3, retained/3]).

            release(A,B,C) -> X = id(A), R = id({B,X}), finish(R,C).
            partial(A,B,C) -> X = id(A), R = id({B,X}), {finish(R,C),B}.
            between(A,B,C) -> X = id(A), R = id({B,X}), V = id(C), finish(R,V).
            retained(A,B,C) -> X = id(A), R = id({B,X}), {finish(R,C),A,X,B}.
            finish(X,Y) -> {X,Y}.
            id(X) -> X.

            probe() ->
                {{b,a},c} = release(a,b,c), {{{b,a},c},b} = partial(a,b,c),
                {{b,a},c} = between(a,b,c), {{{b,a},c},a,a,b} = retained(a,b,c),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_trim_before_complete_release",
            source,
            "e1ccf6b06b24c351c2a67b1da70c2c9d5762d54464d06d8bf3c0457a828202f5"
        );
    }
}
