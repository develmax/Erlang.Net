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
            "8f656e5fe6b50f505151deeef7204c8c9e1e34a9a07e2d75d126fa2ca69d1cb4"
        );
    }
}
