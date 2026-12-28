using T = DirectOtpTraversalNames;

internal static class DirectOtpSharingFixtures
{
    private const string SetList = "sets:to_list/1";
    private const string SetAdd = "sets:add_element/2";
    private const string SetPair = "run(X) -> [pair(Y,X) || Y <- sets:to_list(X)].\npair(A,B) -> {A,B}.";
    private const string Insert = "run(_) -> fun sets:add_element/2.";
    private const string Empty = "run(X) when map_size(X) =:= 0 -> empty; run(_) -> other.";
    private const string NewGraph = "run(_) -> graph:new().";

    internal static readonly (string Source, string[] Imports)[] Accept =
    [
        (SetPair, [T.ErrorCall, SetList]),
        (Insert, [SetAdd]),
        (Empty, []),
        ("run(X) -> skip, X, ok.", []),
        ("run(X) -> sets:is_empty(X).", ["sets:is_empty/1"]),
        ("run(X) -> maps:merge(X,X).", ["maps:merge/2"])
    ];

    internal static readonly (string Source, string[] Imports)[] Reject =
    [
        (SetPair, [T.ErrorCall]),
        ("run(X) -> [pair(Y,Y) || Y <- sets:to_list(X)].\npair(A,B) -> {A,B}.", [T.ErrorCall, SetList]),
        ("run(X) -> [pair(Y,X) || Y <- sets:to_list(X),Y > 0].\npair(A,B) -> {A,B}.", [T.ErrorCall, SetList]),
        ("run(X) -> [pair(Y,X) || Y <- sets:to_list([])].\npair(A,B) -> {A,B}.", [T.ErrorCall, SetList]),
        (Insert, []),
        ("run(_) -> fun sets:add_element/1.", [SetAdd]),
        ("run(_) -> fun sets:del_element/2.", ["sets:del_element/2"]),
        ("run(M) -> fun M:add_element/2.", [SetAdd]),
        ("run(X) when map_size(X) =:= 1 -> yes; run(_) -> no.", []),
        ("run(X) when map_size(hd(X)) =:= 0 -> yes; run(_) -> no.", []),
        ("run(X) when tuple_size(X) =:= 0 -> yes; run(_) -> no.", []),
        ("run(X) -> other, X.", []),
        ("run(X) -> sets:is_empty(X).", []),
        ("run(X) -> maps:merge(X,X).", []),
        ("-compile({inline,[run/1]}).\nrun(X) -> X.", []),
        (NewGraph, []),
        // The generated owner is missing from the one-module fixture.
        (NewGraph, ["graph:new/0"])
    ];
}
