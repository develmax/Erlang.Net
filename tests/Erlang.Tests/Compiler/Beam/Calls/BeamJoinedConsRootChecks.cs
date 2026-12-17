namespace Erlang.Tests;

internal static class BeamJoinedConsRootChecks
{
    internal const string TestName = "compiler/beam/retains-a-joined-value-as-the-cons-heap-root";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_joined_cons_root).
            -export([probe/0, cons/3, retained/3]).

            cons(Tag, X, T) ->
                H = case Tag of first -> id(X); second -> X; _ -> none end,
                [H|T].
            retained(Tag, X, T) ->
                H = case Tag of first -> id(X); _ -> id(T) end,
                {[H|T],H,X}.
            id(X) -> X.

            probe() ->
                [x,t] = cons(first,x,[t]), [x|tail] = cons(second,x,tail), [none] = cons(no,x,[]),
                {[x|t],x,x} = retained(first,x,t), {[t|t],t,x} = retained(other,x,t),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_joined_cons_root",
            source,
            "d7f6a8dedbef87519403796e5c1837eb1f4e9db965f598dc8b121e42f32ac872"
        );
    }
}
