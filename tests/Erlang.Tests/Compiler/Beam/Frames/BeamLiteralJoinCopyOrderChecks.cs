namespace Erlang.Tests;

internal static class BeamLiteralJoinCopyOrderChecks
{
    internal const string TestName = "compiler/beam/orders-independent-literal-copies-by-the-join-peer";

    internal static async Task Run()
    {
        const string source = """
            -module(beam_literal_join_copy_order).
            -export([probe/0, literal/2, dependent/2, third/2]).

            literal(Flag,X) ->
                {A,B} = case Flag of true -> {subject,X}; false -> {X,subject} end,
                use(A,B).
            dependent(Flag,X) ->
                {A,B} = case Flag of true -> {X,{subject,X}}; false -> {X,X} end,
                use(A,B).
            third(Flag,X) ->
                {A,B} = case Flag of one -> {subject,X}; two -> {X,subject}; _ -> {X,X} end,
                use(B,A).
            use(A,B) -> {A,B}.

            probe() ->
                {subject,x} = literal(true,x), {x,subject} = literal(false,x),
                {x,{subject,x}} = dependent(true,x), {x,x} = dependent(false,x),
                {x,subject} = third(one,x), {subject,x} = third(two,x), {x,x} = third(no,x),
                ok.
            """;
        await BeamPassProbe.Verify(
            "beam_literal_join_copy_order",
            source,
            "80d6b7b610b95abf960d1842c74c05362f6187307784366798b546016f21451c"
        );
    }
}
