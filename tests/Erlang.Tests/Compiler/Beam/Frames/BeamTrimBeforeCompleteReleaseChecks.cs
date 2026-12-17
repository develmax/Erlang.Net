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
            "eb55c911cc5c8469acc2e1f9cae272bd6bdd7c6b0c3b42825c6a56d0b80845cc"
        );
    }
}
