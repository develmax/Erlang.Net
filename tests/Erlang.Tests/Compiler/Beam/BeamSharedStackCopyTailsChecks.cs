namespace Erlang.Tests;

internal static class BeamSharedStackCopyTailsChecks
{
    internal const string TestName = "compiler/beam/shares-owned-stack-copy-success-tails";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_shared_stack_copy_tails).
            -export([probe/0, shared/3, keep/3]).

            shared(A,B,X) ->
                R = case id(X) of one -> id(A); two -> id(B); _ -> other end,
                finish(R,A,B).
            keep(A,B,X) ->
                R = case X of one -> id(A); _ -> id(B) end,
                {finish(R,A,B),R,X}.
            finish(R,A,B) -> {A,B,R}.
            id(X) -> X.

            probe() ->
                {a,b,a} = shared(a,b,one), {a,b,b} = shared(a,b,two),
                {a,b,other} = shared(a,b,no), {{a,b,b},b,other} = keep(a,b,other),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_shared_stack_copy_tails",
            source,
            "a145254ae273898212cf2e3a20940524d27173c4b17fd53ccba0dd5dba415048"
        );
    }
}
