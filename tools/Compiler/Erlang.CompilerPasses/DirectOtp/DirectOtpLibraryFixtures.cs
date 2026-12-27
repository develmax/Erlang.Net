using L = DirectOtpLibraryNames;
using S = DirectOtpServiceNames;
using T = DirectOtpTraversalNames;

internal static class DirectOtpLibraryFixtures
{
    private const string Any = "lists:any/2";
    private const string Fold = "lists:foldl/3";
    private const string Active = "erlang:is_process_alive/1";
    private const string Pairs = "run(X) -> #{K => V || K := V <- X, V =/= undefined}.";
    private const string Lambda = "run(X) -> lists:any(fun(Y) -> Y =:= ok end,X).";
    private const string Closure = "run(X) -> lists:foldl(fun(Y,Z) -> {X,Y,Z} end,[],X).";
    private const string Collect = "run(X) -> [A || A <- X, keep(A)].\nkeep({ok,_}) -> true; keep(_) -> false.";
    private const string Local = "run(X) -> F = fun(A,B,C) -> {A,B,C} end, {F(X,X,X),F(X,ok,false)}.";
    private const string Shift = "run(X) when abs(X) bsr 4 =:= 0 -> true; run(_) -> false.";
    private const string Live = "run(X) -> is_process_alive(X).";
    private const string Partial = "run(X) -> lists:any(fun({Y}) -> Y =:= X end,X).";
    private static readonly DirectOtpPlan.Callback PartialSite = new(
        "-run/1-anonymous-1-",
        2,
        0,
        1,
        ClauseName: "-run/1-inlined-0-"
    );
    private const string Name = "-run/1-fun-0-";
    private static readonly DirectOtpPlan.Callback Unary = new(
        Name,
        1,
        0,
        0
    );
    private static readonly DirectOtpPlan.Callback Binary = new(
        Name,
        3,
        0,
        1
    );
    private static readonly string[] Iterator = [L.MapBuild, L.MapIterate, L.MapRefill, T.ErrorCall];
    private static readonly string[] Predicate = [S.ExactCall, T.ErrorCall];

    internal const string Forward = "run(X) -> nested(X).\nnested({A}) -> A.";
    internal static readonly string[] Folded = ["nested/1"];
    internal static readonly string[][] RejectFolded = [[], ["run/1"], ["missing/1"], ["nested/1", "nested/1"]];

    internal static readonly (string Source, string[] Imports, DirectOtpPlan.Callback[]? Sites)[] Accept =
    [
        (Pairs, Iterator, null),
        (Lambda, [Any], [Unary]),
        (Closure, [Fold], [Binary]),
        (Partial, [Any], [PartialSite]),
        (Collect, Predicate, null),
        (Local, [], null),
        (Live, [Active], null),
        (Shift, [], null),
        ("run(X) when X band (X+1) =:= 0 -> ok; run(_) -> error.", [], null),
        ("run(\"xml\") -> true; run(_) -> false.", [], null),
        ("run(X) -> X#{value => X}.", [], null),
        ("run(X) -> X orelse false.", [], null),
        ("run(X) when is_float(X) -> {X,0.0}; run(_) -> false.", [], null),
        ("run(X) -> lists:suffix([],X).", ["lists:suffix/2"], null),
        ("run(X) -> cerl:get_ann(X).", ["cerl:get_ann/1"], null)
    ];

    internal static readonly (string Source, string[] Imports, DirectOtpPlan.Callback[]? Sites)[] Reject =
    [
        (Pairs, [L.MapBuild, L.MapIterate, T.ErrorCall], null),
        (Pairs, [L.MapBuild, L.MapRefill, T.ErrorCall], null),
        (Pairs, [L.MapIterate, L.MapRefill, T.ErrorCall], null),
        (Pairs, [.. Iterator, Any], null),
        ("run(X) -> #{V => K || K := V <- X, V =/= undefined}.", Iterator, null),
        ("run(X) -> #{K => V || K := V <- X, K =/= undefined}.", Iterator, null),
        ("run(X) -> #{K => V || K := V <- X, V =/= X}.", Iterator, null),
        ("run(X) -> #{K => V || K := V <- X}.", Iterator, null),
        ("run(X) -> X#{value := X}.", [], null),
        ("run(X) -> X#{X => true}.", [], null),
        ("run(X) -> X#{first => true,second => false}.", [], null),
        (Lambda, [Any], null),
        (Lambda, [], [Unary]),
        (Lambda, [Any, Fold], [Unary]),
        (Lambda, [Any], [Binary]),
        (Lambda, [Any], [Unary with { ClauseName = PartialSite.ClauseName }]),
        (Partial, [Any], [PartialSite with { ClauseName = null }]),
        (Partial, [Any], [PartialSite with { ClauseName = "-run/1-inlined-1-" }]),
        (Partial, [Any], [PartialSite with { ClauseName = "-other/1-inlined-0-" }]),
        (Lambda, [Any], [Unary with { Name = "-wrong/1-fun-0-" }]),
        (Lambda, [Any], [Unary with { At = 2, ExpandedFrom = "absent/1" }]),
        (Lambda, [Any], [Unary, Unary with { Name = "-run/1-fun-1-", Index = 1 }]),
        (Closure, [Fold], [Unary]),
        (Closure, [Fold], [Binary with { Arity = 2, Free = 0 }]),
        (Closure, [], [Binary]),
        (Collect, [Any, .. Predicate], null),
        ("run(X) -> [B || {_,B} <- X, keep(B)].\nkeep(_) -> true.", Predicate, null),
        ("run(X) -> [A || A <- X, keep(X)].\nkeep(_) -> true.", Predicate, null),
        ("run(X) -> [A || A <- X, keep(A), keep(A)].\nkeep(_) -> true.", Predicate, null),
        ("run(X) -> [A || A <- X, run(A)].", Predicate, null),
        ("run(X) -> [A*B || A <- X, B <- X].", [], null),
        ("run(X) -> [A*B || A <- [X,X], B <- [A,A]].", [], null),
        ("run(X) -> [A div B || A <- [X,X], B <- X].", [], null),
        ("run(X) -> F = fun(A,B,C) -> {A,B,C} end, {F(X,X,X),F}.", [], null),
        ("run(X) -> F = fun(A,B,C) -> {A,B,C} end, {F(X,X,X),F(X,X)}.", [], null),
        ("run(X) -> F = fun(A,B,C) when is_list(A) -> {A,B,C} end, {F(X,X,X)}.", [], null),
        ("run(X) when X bsr X =:= 0 -> ok; run(_) -> false.", [], null),
        ("run(X) when abs(X) bsr 1 =:= 2 -> ok; run(_) -> false.", [], null),
        ("run(X) when X band X =:= 1 -> ok; run(_) -> false.", [], null),
        ("run(X) -> X(1,2,3).", [], null),
        (Live, [], null),
        (Live, [Active], [Unary]),
        ("run(X) -> cerl:c_atom(X).", ["cerl:c_atom/1"], null),
        ("run(X) -> file:read_file(X).", ["file:read_file/1"], null)
    ];
}
