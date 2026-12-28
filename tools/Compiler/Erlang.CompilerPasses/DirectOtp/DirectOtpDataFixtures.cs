using C = DirectOtpDataNames;
using T = DirectOtpTraversalNames;

internal static class DirectOtpDataFixtures
{
    private const string Bits = "run(<<X:16/big-unsigned-integer,Rest/binary>>) -> {X,Rest}; run(_) -> false.";
    private const string Triple = "run(<<X:32/little-signed-integer,Y:16/little-unsigned-integer,T/binary>>) -> {X,Y,T}.";
    private const string Unary = "run(X) -> [item(A) || A <- X].\nitem(Y) -> {Y}.";
    private const string Callback = "run(X) -> lists:flatmap(fun item/1,X).\nitem(Y) -> [Y].";
    private const string Float = "erlang:float/1";
    private static readonly DirectOtpPlan.Callback Item = new(
        "item",
        1,
        0,
        0
    );

    internal static readonly (string Source, string[] Imports, DirectOtpPlan.Callback[]? Sites)[] Accept =
    [
        (Bits, [], null),
        (Triple, [], null),
        ("run(<<>>) -> true; run(<<V:32/big-signed-integer,T/binary>>) -> [V|T].", [], null),
        ("run(<<A:16/little-signed-integer,T/binary>>) when A > 0 -> {A,T}.", [], null),
        ("run(<<A:16/big-unsigned-integer,A:16/big-unsigned-integer,T/binary>>) -> T.", [], null),
        ("run(X) when X >= $A -> X =< $Z; run(_) -> false.", [], null),
        (Unary, [T.ErrorCall], null),
        ("run(X) -> case lists:all(X, []) of true -> true; _ -> false end.", [C.AllItems], null),
        ("run(X) -> case lists:all(X, []) of true -> false; _ -> true end.", [C.AllItems], null),
        ("run(X) -> {[item(A) || A <- X]}.\nitem(Y) -> {Y}.", [T.ErrorCall], null),
        (Callback, [C.FlatMap], [Item]),
        ("run(X) when X band 16#E0 =:= 16#C0 -> yes; run(_) -> no.", [], null),
        ("run(X) -> lists:all(fun item/1,X).\nitem(Y) -> Y.", [C.AllItems], [Item])
    ];

    internal static readonly (string Source, string[] Imports, DirectOtpPlan.Callback[]? Sites)[] Reject =
    [
        ("run(<<X:16,T/binary>>) -> {X,T}.", [], null),
        ("run(<<X:16/big-unsigned-integer,T>>) -> {X,T}.", [], null),
        ("run(<<X:16/big-unsigned-integer,T:1/binary>>) -> {X,T}.", [], null),
        ("run(<<N:16/big-unsigned-integer,X:N/big-unsigned-integer,T/binary>>) -> {X,T}.", [], null),
        ("run(<<X:8/big-unsigned-integer,T/binary>>) -> {X,T}.", [], null),
        ("run(<<X:16/native-unsigned-integer,T/binary>>) -> {X,T}.", [], null),
        ("run(<<X:16/big-signed-integer,T/bitstring>>) -> {X,T}.", [], null),
        ("run(<<X:16/big-signed-integer>>) -> X.", [], null),
        ("run(<<X/utf8,T/binary>>) -> {X,T}.", [], null),
        ("run(<<X:32/big-float,T/binary>>) -> {X,T}.", [], null),
        ("run(<<X:16/big-unsigned-integer,_:16/big-unsigned-integer,Y:16/big-unsigned-integer,T/binary>>) -> {X,Y,T}.", [], null),
        ("run(X) -> <<X:16>>.", [], null),
        (Bits, [Float], null),
        (Triple, [C.FlatMap], null),
        (Unary, [C.FlatMap], null),
        (Callback, [C.FlatMap], null),
        (Callback, [C.FlatMap], [Item with { Arity = 2 }]),
        (Callback, [C.FlatMap], [Item with { Free = 1 }]),
        (Callback, [C.FlatMap], [Item with { Name = "other" }]),
        (Callback, [], [Item]),
        ("run(X) when X band 256 =:= 1 -> true.", [], null),
        ("run(X) when X band 255 =:= 256 -> true.", [], null),
        ("run(X) -> [item(A) || A <- X, is_integer(A)].\nitem(Y) -> {Y}.", [T.ErrorCall], null),
        ("run(X) -> [item(A) || {A} <- X].\nitem(Y) -> {Y}.", [T.ErrorCall], null),
        ("run(X) -> lists:all(fun item/1,X).\nitem(Y) -> Y.", [C.FlatMap], [Item])
    ];
}
