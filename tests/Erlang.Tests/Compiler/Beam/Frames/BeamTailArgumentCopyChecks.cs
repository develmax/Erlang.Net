namespace Erlang.Tests;

internal static class BeamTailArgumentCopyChecks
{
    internal const string TestName = "compiler/beam/composes-redundant-tail-argument-copies";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_tail_argument_copy).
            -export([probe/0, permute/3, repeated/3, literal/3]).

            permute(A,B,C) -> use(C,A,B).
            repeated(A,B,C) -> use(B,{A,C},B).
            literal(A,B,C) -> use(fixed,{C,B},A).
            use(A,B,C) -> {A,B,C}.

            probe() ->
                {c,a,b} = permute(a,b,c), {b,{a,c},b} = repeated(a,b,c), {fixed,{c,b},a} = literal(a,b,c),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_tail_argument_copy",
            source,
            "326241dda1884ffe7c9081474ab4c174512457700615972f2d8524f68cbc3c8b"
        );
    }
}
