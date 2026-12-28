using N = DirectOtpLibraryNames;

internal static class DirectOtpTypeFixtures
{
    private const string Project = "run(X) -> [V || I := V <- X, is_integer(I)].";
    private const string Pair = "run(X) -> #{K => V || K := V <- X, is_integer(K)}.";
    private const string Fallback = "run(X) -> maybe {ok,V} ?= X, V else _ -> none end.";

    internal const string LookupMfa = "lookup/2";
    internal const string LookupExport = "-export([lookup/2]).\n";
    private const string Body = "lookup(Key,Map) -> case Map of #{Key := V} -> V; #{} -> any end.";
    private const string Caller = "run({Key,Map}) -> {ok,lookup(Key,Map)}.\n";
    internal const string Lookup = Caller + Body;
    internal static readonly string[] RejectLookup =
    [
        "run(_) -> ok.\n" + Body,
        "run({K,M}) -> {lookup(K,M),lookup(K,M)}.\n" + Body,
        "run({K,M}) -> lookup(K,M).\n" + Body,
        "run({K,M}) -> lookup(K,M), ok.\n" + Body,
        Caller + "lookup(K,M) -> case M of #{K := V} -> V; _ -> any end.",
        Caller + "lookup(K,M) -> case M of #{K := V} -> V; #{} -> K end.",
        Caller + "lookup(K,M) -> case M of #{K := V} -> {ok,V}; #{} -> any end.",
        Caller + "lookup(K,M) when is_map(M) -> case M of #{K := V} -> V; #{} -> any end."
    ];

    internal static readonly (string Source, string[] Imports)[] Accept =
    [
        ("run(X) -> <<X:8>>.", []),
        ("run(X) -> <<X:64>>.", []),
        ("run({A,B}) -> <<A/binary,B/binary>>.", []),
        ("run({A,B}) -> <<A/bits,B/bits>>.", []),
        ("run(<<H:16/big,T/binary>>) -> {H,T}; run(_) -> none.", []),
        ("run({N,B}) -> case B of <<H:N/signed,T/binary>> -> {H,T}; _ -> none end.", []),
        ("run(X) when X =:= #{} -> yes; run(_) -> no.", []),
        ("run(X) when is_integer(X), -(1 bsl 59) =< X, X =< (1 bsl 59)-1 -> yes; run(_) -> no.", []),
        ("run(X) -> X#{1 => true}.", []),
        ("run(#{1 := X}) -> X; run(_) -> bad.", []),
        ("run({A,B}) when map_size(A) > map_size(B) -> yes; run(_) -> no.", []),
        ("run(X) -> try X catch error:_ when X < 0 -> bad end.", []),
        (Fallback, []),
        (Project, [N.MapIterate, N.MapRefill]),
        (Pair, [N.MapIterate, N.MapRefill, N.MapBuild])
    ];

    internal static readonly (string Source, string[] Imports)[] Reject =
    [
        ("run(X) -> <<X:12>>.", []),
        ("run(X) -> <<X:32>>.", []),
        ("run(X) -> <<X:8/little>>.", []),
        ("run(X) -> <<X:16/signed>>.", []),
        ("run(X) -> <<X:8,X:8,X:8>>.", []),
        ("run(X) -> <<X:64/float>>.", []),
        ("run(X) -> <<X:X>>.", []),
        ("run(X) -> <<X/utf8>>.", []),
        ("run(X) -> <<(X + 1):8>>.", []),
        ("run(<<H:16/little,T/binary>>) -> {H,T}; run(_) -> none.", []),
        ("run(<<H:24/big,T/binary>>) -> {H,T}; run(_) -> none.", []),
        ("run({N,B}) -> case B of <<H:N/signed-little,T/binary>> -> {H,T}; _ -> none end.", []),
        ("run({N,B}) -> case B of <<H:N/unsigned,T/bitstring>> -> {H,T}; _ -> none end.", []),
        ("run(X) -> try X catch error:bad -> X; error:_ -> Y = X, Y end.", []),
        ("run(X) -> try X catch error:_ when is_integer(X) -> X end.", []),
        ("run(X) -> try X catch error:_ -> X after X end.", []),
        ("run(X) when -(2 bsl 59) =< X -> yes; run(_) -> no.", []),
        ("run(X) when X =< (1 bsl 59)-2 -> yes; run(_) -> no.", []),
        ("run(X) when map_size(X) > length(X) -> yes; run(_) -> no.", []),
        ("run(X) -> [V || _ := V <- X].", [N.MapIterate, N.MapRefill]),
        ("run(X) -> [V || K := L <- X, V <- L, is_atom(K)].", [N.MapIterate, N.MapRefill]),
        ("run(X) -> [V || K := V <- maps:new(), K =:= X].", [N.MapIterate, N.MapRefill]),
        (Project, []),
        (Project, [N.MapIterate]),
        (Project, [N.MapRefill]),
        (Pair, [N.MapIterate, N.MapRefill]),
        (Fallback, [N.MapIterate])
    ];
}
