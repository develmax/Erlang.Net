namespace Erlang.Tests;

internal static class BeamOwnedFrameSuffixChecks
{
    internal const string TestName = "compiler/beam/removes-init-only-slots-from-an-owned-nonzero-frame";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_owned_frame_suffix).
            -export([probe/0, frame/2, read/2, checked/2]).

            frame({A,B},X) -> V = id(A), {id(B),V,X}.
            read({A,B}=T,X) -> V = id(A), {id(B),V,X,T}.
            checked({A,B},X) ->
                V = id(A),
                case X of B -> {V,B}; _ -> {id(X),V,A} end.
            id(X) -> X.

            probe() ->
                T = {a,b}, {b,a,x} = frame(T,x), {b,a,x,T} = read(T,x),
                {a,b} = checked(T,b), {x,a,a} = checked(T,x),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_owned_frame_suffix",
            source,
            "8e985cdf504d68e1103ef371ed3916e830694ac8e4d8918fe77a67a3cdfc0999"
        );
    }
}
