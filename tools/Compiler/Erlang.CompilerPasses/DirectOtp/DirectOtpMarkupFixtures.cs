using C = DirectOtpDataNames;
using N = DirectOtpNames;
using S = DirectOtpServiceNames;

// Narrow diagnostic fixtures independent of the nine release modules.
internal static class DirectOtpMarkupFixtures
{
    private const string Pair = "run(X) -> <<A:4,B:4>> = <<X>>, {A,B}.";
    private const string Arity = "run(X) -> {A,B,C} = pick(X), [A,B,C].\npick(X) -> case X of a -> {1,2,3}; _ -> {4,5} end.";
    private const string Invert = "run(X) -> not is_integer(X).";
    private const string Split = "run(X) -> string:tokens(X,\":\").";
    private const string Append = "run(X) -> [add(X) ++ Y || Y <- X] ++ add(X).\nadd(Z) -> [Z].";
    private const string TokenCall = "string:tokens/2";
    private const string Transform = "run(X) -> lists:map(X, []).";
    private const string Missing = "-import(xmerl_lib, [export_text/1]).\nrun(X) -> export_text(X).";
    private const string Unknown = "-import(xmerl_lib, [simplify_content/1]).\nrun(X) -> simplify_content(X).";

    internal static readonly (string Source, string[] Imports)[] Accept =
    [
        (Pair, []),
        (Append, [S.AppendCall, DirectOtpTraversalNames.ErrorCall]),
        ("run(X) -> [add(X + 1) ++ Y || Y <- X] ++ add(X).\nadd(Z) -> [Z].", [S.AppendCall, DirectOtpTraversalNames.ErrorCall, "erlang:+/2"]),
        (Arity, [C.TupleSize]),
        (Invert, [N.IntegerGuardMfa, S.ExactCall]),
        (Split, [TokenCall]),
        (Transform, [C.VariableMap]),
        ("run(X) when X == $a; X == 7 -> yes; run(_) -> no.", []),
        ("run(X) when X =/= $a -> {other,X}; run(_) -> same.", [])
    ];

    internal static readonly (string Source, string[] Imports)[] Reject =
    [
        ("run(X) -> <<A:4,B:4>> = <<X:8>>, {A,B}.", []),
        ("run(X) -> <<A:4,B:4>> = <<X/integer>>, {A,B}.", []),
        ("run(X) -> <<A:4,B:4>> = <<X,X>>, {A,B}.", []),
        ("run(X) -> <<A:4,B:4>> = <<(X+1)>>, {A,B}.", []),
        ("run(X) -> <<A:4,B:4>> = <<42>>, {A,B,X}.", []),
        ("run(X) -> <<A:3,B:5>> = <<X>>, {A,B}.", []),
        ("run(X) -> <<A:4,B:4/signed>> = <<X>>, {A,B}.", []),
        ("run(X) -> <<A:4,A:4>> = <<X>>, A.", []),
        ("run(X) -> <<X:4,A:4>> = <<X>>, A.", []),
        ("run(X) -> <<A:4,_:4>> = <<X>>, A.", []),
        ("run(X) -> <<A:4>> = <<X>>, A.", []),
        (Pair, [C.TupleSize]),
        (Append, [DirectOtpTraversalNames.ErrorCall, C.TupleSize]),
        ("run(X) -> [X ++ Y || Y <- X] ++ X.", [S.AppendCall, DirectOtpTraversalNames.ErrorCall]),
        ("run(X) -> [add(X) ++ Y || Y <- X] ++ add(0).\nadd(Z) -> [Z].", [S.AppendCall, DirectOtpTraversalNames.ErrorCall]),
        ("run(X) -> [add(X) ++ Y || Y <- X, true] ++ add(X).\nadd(Z) -> [Z].", [S.AppendCall, DirectOtpTraversalNames.ErrorCall]),
        ("run(X) -> {A,B,C} = single(X), [A,B,C].\nsingle(X) -> {1,2,X}.", [C.TupleSize]),
        ("run(X) -> {A,B,C} = pick(X), [A,B,C].\npick(X) -> case X of a -> {1,2,3}; _ -> X end.", [C.TupleSize]),
        ("run(X) -> {A,B,C} = pick(X), [A,B,C].\npick(X) -> case X of a -> {1,2}; _ -> {3,4} end.", [C.TupleSize]),
        (Invert, []),
        (Invert, [N.IntegerGuardMfa]),
        (Invert, [S.ExactCall]),
        (Split, []),
        (Transform, []),
        (Transform, [C.FlatMap]),
        (Missing, []),
        (Unknown, ["xmerl_lib:simplify_content/1"]),
        ("run(X) -> X:export_text([]).", []),
        ("run(X) -> string:tokens(X, [], []).", [TokenCall])
    ];
}
