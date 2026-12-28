using L = DirectOtpLibraryNames;

internal static class DirectOtpCallTypeFixtures
{
    internal const string Header = "-module(beam_call_types).\n-export([run/1]).\n";
    private const string Range = "run(X) when not is_integer(X,0,((1 bsl 24)-1)-1) -> a; run(_) -> b.";
    private const string Short = "run(X) when length(X) =< 5 -> a; run(_) -> b.";
    private const string Predicate = "run(X) -> lists:any(fun erlang:is_boolean/1,X).";
    private const string Internal = "run(X) -> erl_internal:arith_op(X,2).";
    private const string Call = "erl_internal:arith_op/2";
    private const string Any = "lists:any/2";

    internal static readonly (string Source, string[] Imports)[] Accept =
    [
        (Range, []),
        (Short, [L.LengthCall]),
        (Predicate, [Any]),
        (Internal, [Call]),
        ("run(_) -> (1 bsl 58)-1.", []),
        ("run(X) when X < -1 -> a; run(_) -> b.", []),
        ("run(X) when length(X) =< 0 -> a; run(_) -> b.", [L.LengthCall]),
        ("run(X) when is_integer(X,0,1 bsl 62) -> ok; run(_) -> no.", []),
        ("-record(r,{a,b,c}).\nrun(X) -> X#r{c=#{}}.", [DirectOtpTraversalNames.ErrorCall])
    ];

    internal static readonly (string Source, string[] Imports)[] Reject =
    [
        (Range, [L.LengthCall]),
        (Predicate, []),
        (Internal, []),
        (Internal, [Call, "erl_internal:comp_op/2"]),
        ("run(X) when is_integer(X,0,1 bsl X) -> a; run(_) -> b.", []),
        ("run(X) when is_integer(X,0,1 bsl 63) -> a; run(_) -> b.", []),
        ("run(X) when is_integer(X,0,1 bsl -1) -> a; run(_) -> b.", []),
        ("run(X) when is_integer(X,0,2 bsl 24) -> a; run(_) -> b.", []),
        ("run(X) when not is_integer(X,0,X+1) -> a; run(_) -> b.", []),
        ("run(X) when length(X) =< 6 -> a; run(_) -> b.", [L.LengthCall]),
        ("run(X) when length(X) < 5 -> a; run(_) -> b.", [L.LengthCall]),
        ("run(X) when length(X) =< X -> a; run(_) -> b.", [L.LengthCall]),
        ("run(X) -> lists:any(fun erlang:is_integer/1,X).", [Any]),
        ("run(X) -> lists:any(fun erlang:is_boolean/2,X).", [Any]),
        ("run(X) -> lists:any(fun other:is_boolean/1,X).", [Any]),
        ("run(X) -> erl_internal:bif(X,1).", ["erl_internal:bif/2"]),
        ("run(X) -> (1 bsl X)-1.", []),
        ("run(_) -> (1 bsl 63)-1.", []),
        ("run(_) -> (1 bsl 58)-2.", []),
        ("run(X) -> [X || _ <- X].", []),
        ("run(X) -> tuple_sizes(X).\ntuple_sizes(X) -> [A || A <- X].", []),
        ("run(X) -> mixed_arith_types(X).\nmixed_arith_types(X) -> [any || _ <- X].", []),
        ("-record(r,{a,b,c}).\nrun(X) -> X#r{c=#{key=>value}}.", [DirectOtpTraversalNames.ErrorCall])
    ];
}
