namespace Erlang.Tests;

internal static class BeamOverwrittenFrameMoveChecks
{
    internal const string TestName = "compiler/beam/removes-only-frame-writes-overwritten-before-a-root-scan";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_overwritten_frame_move).
            -export([probe/0, overwrite/2, observed/2, split/3]).

            overwrite(X,Y) -> _ = id(X), R = id(Y), {id(R),Y}.
            observed(X,Y) -> L = id(X), R = id(Y), {id(R),Y,L}.
            split(X,Y,B) -> L = id(X), V = case B of true -> id(Y); false -> L end, {id(V),X}.
            id(X) -> X.

            probe() ->
                {y,y} = overwrite(x,y), {y,y,x} = observed(x,y),
                {y,x} = split(x,y,true), {x,x} = split(x,y,false),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_overwritten_frame_move",
            source,
            "29898e14404383f561f9016a61e0d2479f382f4f46662b2bf39931166caa6ea5"
        );
    }
}
