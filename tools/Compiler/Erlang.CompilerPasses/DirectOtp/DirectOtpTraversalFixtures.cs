internal static class DirectOtpTraversalFixtures
{
    internal const string Reverse = "lists:reverse/1";
    internal const string Map = "lists:map/2";
    internal const string Fold = "run(X) -> walk(X, []).\nwalk([], A) -> lists:reverse(A); walk([X|Xs],A) -> walk(Xs,[X|A]).";
    internal const string Collect = "run(X) -> [keep(I) || I <- X].\nkeep(I) -> {ok,I}.";
    internal const string Callback = "run(X) -> lists:map(fun(I) -> {I,X} end,X).";

    internal static readonly (string Source, string[] Imports, bool Fingerprint)[] Reject =
    [
        (Fold, [], false),
        (Fold, [Reverse, Map], false),
        (Fold, [Reverse], true),
        (Collect, [], false),
        (Callback, [Map], false),
        ("run(X) -> lists:map(fun(I,J) -> {I,J} end,X).", [Map], true),
        ("run(X) -> lists:map(fun(X) -> X end,X).", [Map], true),
        ("run(X) -> lists:map(fun(I) -> I end,lists:map(fun(J) -> J end,X)).", [Map], true),
        ("run(X) -> lists:map(X,[]).", [Map], true),
        ("run(X) -> fun(Y) -> {X,Y} end.", [], true),
        ("run(X) -> [run(I) || I <- X].", [DirectOtpTraversalNames.ErrorCall], false),
        ("run(X) -> [keep(I) || {I} <- X].\nkeep(I) -> I.", [DirectOtpTraversalNames.ErrorCall], false),
        ("run(X) -> [keep(I) || I <- X, is_atom(I)].\nkeep(I) -> I.", [DirectOtpTraversalNames.ErrorCall], false),
        ("run(X) -> [run(X)].", [], false),
        ("run(X) -> loop(X).\nloop(X) -> run(X).", [], false),
        ("run(X) -> {yes,X}.\nunused(Y) -> Y.", [], false),
        ("run(X) -> X(X).", [], false),
        ("run(X) -> X:reverse([]).", [Reverse], false),
        ("run(X) -> lists:sort(X).", ["lists:sort/1"], false),
        ("run(X) -> X#{a => true}.", [], false),
        ("run(X) -> X = tagged, ok.", [], false),
        ("run(X) when X < 2 -> ok.", [], false),
        ("run(X) -> {exit(X)}.", [DirectOtpTraversalNames.ExitCall], false),
        ("run(X) -> receive X -> ok after 0 -> error end.", [], false),
        ("-compile(export_all).\nrun(X) -> X.", [], false)
    ];
}
