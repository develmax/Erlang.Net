namespace Erlang.Tests;

internal static class BeamGuardedReturningTailFrameChecks
{
    internal const string TestName = "compiler/beam/promotes-guarded-tail-arguments-after-one-returning-call";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_guarded_returning_tail_frame).
            -export([probe/0, pass/3, keep/3, depends/3]).

            pass({ok,V}, X, N) when is_integer(N), N > 0 ->
                Y = id(X), finish(V,Y,N);
            pass(T, X, N) -> {no,T,X,N}.
            keep({ok,V}=T, X, N) -> Y = id(X), {T,finish(V,Y,N)}.
            depends({ok,V}, X, N) -> Y = id({V,X}), finish({Y,V},Y,N).
            finish(A,B,C) -> {A,B,C}.
            id(X) -> X.

            probe() ->
                {a,b,2} = pass({ok,a},b,2), {no,{ok,a},b,0} = pass({ok,a},b,0),
                {no,other,b,2} = pass(other,b,2), {{ok,x},{x,y,z}} = keep({ok,x},y,z),
                {{{a,b},a},{a,b},c} = depends({ok,a},b,c),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_guarded_returning_tail_frame",
            source,
            "08cffd429cb8ae4f4f32b73daf918951f6495b0fae0f4dacba45adb2004e643c"
        );
    }
}
