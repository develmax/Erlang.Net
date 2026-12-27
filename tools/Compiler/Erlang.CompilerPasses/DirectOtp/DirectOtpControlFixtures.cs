using C = DirectOtpControlNames;
using N = DirectOtpNames;

internal static class DirectOtpControlFixtures
{
    private const string Try = "run(X) -> try {tag,Y} = X, throw(Y) catch throw:E -> E end.";
    private const string Dynamic = "run({M,F,X,Y}) -> catch M:F(X,Y).";
    private const string Bounds = "run(X) when is_integer(X), X >= 0 -> (X > 0) andalso (X =< 256).";
    private const string Boolean = "run(true) -> true; run(false) -> true; run(_) -> false.";
    private const string Ets = "run(X) -> catch ets:lookup(X,key).";
    private const string Start = "run(_) -> ftp_sup:start_link().";
    private const string AtomList = "run(X) -> atom_to_list(X).";

    internal static readonly (string Source, string[] Imports)[] Accept =
    [
        (Try, [C.RaiseCall]),
        (Dynamic, []),
        (Bounds, [N.IntegerGuardMfa, C.AtLeastCall]),
        (Boolean, [C.BooleanCall]),
        (Ets, [C.LookupCall]),
        (AtomList, [C.AtomListCall])
    ];

    internal static readonly (string Source, string[] Imports)[] Reject =
    [
        (Try, [C.BooleanCall]),
        (Boolean, [C.RaiseCall]),
        (Dynamic, [C.LookupCall]),
        (Bounds, [N.IntegerGuardMfa, C.BooleanCall]),
        (Ets, []),
        (Start, []),
        (Start, [C.StartLinkCall]),
        (AtomList, []),
        ("run(true) -> true; run(false) -> false; run(_) -> false.", [C.BooleanCall]),
        ("run(true) -> true; run(true) -> true; run(_) -> false.", [C.BooleanCall]),
        ("run({M,F,X,Y}) -> M:F(X,Y).", []),
        ("run({M,F,X}) -> catch M:F(X).", []),
        ("run({M,F,X,Y}) -> catch throw(M:F(X,Y)).", []),
        ("run({M,X}) -> catch M:user_err(X,[]).", []),
        ("run({M,F,X,Y}) -> catch {M:F(X,Y)}.", []),
        ("run(X) -> catch ets:delete(X,key).", ["ets:delete/2"]),
        ("run(X) -> try throw(X) catch exit:E -> E end.", [C.RaiseCall]),
        ("run(X) -> try throw(X) catch throw:E -> {error,E} end.", [C.RaiseCall]),
        ("run(X) -> try throw(X) catch throw:E -> E after ok end.", [C.RaiseCall]),
        ("run(X) -> try throw(X) catch throw:E:S -> {E,S} end.", [C.RaiseCall]),
        ("run(X) when is_atom(X) -> ok.", ["erlang:is_atom/1"]),
        ("run(X) -> (X > 0) orelse false.", []),
        ("run(X) -> X >= atom.", []),
        ("run(X) -> [Y] = X, Y.", []),
        ("run(X) -> X = tagged, ok.", []),
        ("run(X) -> X + 1.", ["erlang:+/2"]),
        ("run(X) -> receive X -> ok after 0 -> error end.", [])
    ];
}
