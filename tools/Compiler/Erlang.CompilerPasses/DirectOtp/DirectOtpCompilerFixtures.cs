using C = DirectOtpCompilerNames;
using T = DirectOtpTraversalNames;

internal static class DirectOtpCompilerFixtures
{
    private const string Project = "run(X) -> [pair(X,Y) || Y <- X].\npair(A,B) -> {A,B}.";
    private const string Named = "run(X) -> lists:foldl(fun pair/2,[],X).\npair(A,B) -> {A,B}.";
    private const string Triple = "run(X) -> maps:fold(fun(K,V,A) -> [{K,V}|A] end,[],X).";
    private const string MapFold = C.MapFold;
    private const string Fold = C.ListFold;
    private const string Head = "run(X) -> hd(X).";
    private const string Name = "pair";
    private const string Anonymous = "-run/1-fun-0-";
    private static readonly DirectOtpPlan.Callback Pair = new(
        Name,
        2,
        0,
        0
    );
    private static readonly DirectOtpPlan.Callback Three = new(
        Anonymous,
        3,
        0,
        0
    );

    internal static readonly (string Source, string[] Imports, DirectOtpPlan.Callback[]? Sites)[] Accept =
    [
        (Project, [T.ErrorCall], null),
        (Project, [], null),
        (Named, [Fold], [Pair]),
        (Triple, [MapFold], [Three]),
        (Head, [C.HeadCall], null),
        ("run(X) when is_map(X) -> X#{X => true}; run(X) -> X.", [], null),
        ("run(X) when is_record(X,key,2) -> true; run(_) -> false.", [], null),
        ("run({X,Y}) when X /= Y -> true; run(_) -> false.", [], null),
        ("run(X) -> (X + 1) > X.", [], null),
        ("run(X) -> maps:get(X,X,undefined).", [], null),
        ("run(_) -> fun erlang:'<'/2.", [], null),
        ("run(_) -> fun erlang:'=<'/2.", [], null),
        ("run(_) -> fun erlang:'>='/2.", [], null),
        ("run(X) -> X#{X := true}.", [], null),
        ("run(X) -> X#{X => X,key => true}.", [], null),
        ("run(X) -> [K || {K,_} <:- X].", [T.ErrorCall], null),
        ("run(X) -> [V || {K,V} <- X, K =:= V].", [T.ErrorCall], null),
        ("run(X) -> try throw(X) catch throw:ok -> X end.", [], null),
        ("run(X) -> try throw(X) catch _:_ -> X end.", [], null),
        ("run(X) -> X orelse error(bad), X.", [], null),
        ("run({X,Y}) when X rem Y =:= 0 -> X; run(_) -> false.", [], null),
        ("run(X) when X =:= [] -> true; run(_) -> false.", [], null),
        ("run(X) when is_boolean(X) -> true; run(_) -> false.", [], null),
        ("run(X) when is_bitstring(X) -> true; run(_) -> false.", [], null),
        ("run(X) when is_function(X) -> true; run(_) -> false.", [], null),
        ("run(X) when is_tuple(X) -> true; run(_) -> false.", [], null),
        ("run(X) when is_number(X) -> true; run(_) -> false.", [], null),
        ("run(X) -> Y = {_, _} = X, Y.", [], null),
        ("run(X) -> if X > 1 -> X; X < 0 -> 0 end.", [], null)
    ];

    internal static readonly (string Source, string[] Imports, DirectOtpPlan.Callback[]? Sites)[] Reject =
    [
        (Project, [Fold], null),
        (Project, [C.HeadCall, T.ErrorCall], null),
        ("run(X) -> [pair(Y,X) || Y <- X].\npair(A,B) -> {A,B}.", [T.ErrorCall], null),
        ("run(X) -> [pair(X,Y) || Y <- X,Y > 0].\npair(A,B) -> {A,B}.", [T.ErrorCall], null),
        ("run(X) -> [pair(X,Y) || Y <- X,Z <- Y,is_atom(Z)].\npair(A,B) -> {A,B}.", [T.ErrorCall], null),
        (Named, [], [Pair]),
        (Named, [Fold], null),
        (Named, [Fold], [Pair with { Arity = 1 }]),
        (Named, [Fold], [Pair with { Free = 1 }]),
        (Named, [Fold], [Pair with { Name = Anonymous }]),
        (Named, [Fold], [Pair with { ClauseName = Name }]),
        (Named, [Fold], [Pair with { ExpandedFrom = Name, At = 3 }]),
        (Named, [Fold], [Pair, Three with { Index = 1 }]),
        (Triple, [MapFold], null),
        (Triple, [], [Three]),
        (Triple, [MapFold], [Three with { Free = 1 }]),
        (Triple, [MapFold], [Three with { Arity = 2 }]),
        (Triple, [MapFold], [Pair]),
        (Head, [], null),
        (Head, [C.HeadCall, MapFold], null),
        ("run(X) -> X#{hd(X) => true}.", [C.HeadCall], null),
        ("run(X) -> X#{hd(X) := true}.", [C.HeadCall], null),
        ("run(X) -> X#{X => X,hd(X) => true}.", [C.HeadCall], null),
        ("run(X) -> [K || {K,_} <:- X].", [Fold], null),
        ("run(X) -> [K || {K,_} <:- X, K > 1, V <- X, V =:= K].", [T.ErrorCall], null),
        ("run(X) -> try X catch throw:X -> X end.", [], null),
        ("run(X) -> try X catch throw:ok -> X after X end.", [], null),
        ("run(X) -> try X catch exit:ok -> X end.", [], null),
        ("run(X) when is_integer(X) -> X; run(_) -> false.", [Fold], null),
        ("run(X) -> X orelse error(bad), X.", [MapFold], null),
        ("run(X) -> [X || X <- X].", [T.ErrorCall], null),
        ("run(X) -> [K || {K,_} <- X, F <- K, F =:= false].", [T.ErrorCall], null),
        ("run(X) -> X -- [].", [], null),
        ("run(_) -> fun erlang:'<'/1.", [], null),
        ("run(_) -> fun erlang:'>'/2.", [], null),
        ("run(_) -> fun other:'<'/2.", [], null),
        ("run(X) -> fun X:'=<'/2.", [], null),
        ("run(X) -> fun erlang:X/2.", [], null),
        ("run(X) -> fun erlang:'<'/X.", [], null)
    ];
}
