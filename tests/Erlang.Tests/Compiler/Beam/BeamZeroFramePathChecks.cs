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
            "cdb12e439a5e485a2f4413027dc9399d91bd32a532e6a2c668fcb38fcb2f4459"
        );
    }
}
