namespace Erlang.Tests;

internal static class BeamZeroFramePathChecks
{
    internal const string TestName = "compiler/beam/places-zero-slot-frames-only-on-calling-paths";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_zero_frame_path).
            -export([probe/0, choose/1, two/2]).

            choose(stop) -> done;
            choose({run,X}) -> id(X), ok;
            choose(X) -> {other,X}.
            two(X, true) -> id(X), id(X);
            two(X, false) -> X.
            id(X) -> put(invoked,X).

            probe() ->
                done = choose(stop), undefined = get(invoked), ok = choose({run,a}), a = erase(invoked),
                {other,other} = choose(other), v = two(v,false), undefined = get(invoked),
                v = two(v,true), v = erase(invoked),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_zero_frame_path",
            source,
            "c0835d6c365b0c7f341d5673975cde9feb18625e5c061fe282dccb8d9faa6747"
        );
    }
}
