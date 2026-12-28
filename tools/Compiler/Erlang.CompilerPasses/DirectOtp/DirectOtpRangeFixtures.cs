using D = DirectOtpDataNames;
using L = DirectOtpLibraryNames;

internal static class DirectOtpRangeFixtures
{
    private const string HexDigit = "run({C,B}) when is_integer(C, $A, B+($A-10-1)) -> yes; run(_) -> no.";
    private const string Predicate = "run(X) -> is_integer(X, 0, 255).";
    private const string Decimal = "run(X) when is_integer(X, $0, $9) -> +1; run(_) -> 0.";
    private const string Parse = "run(X) -> list_to_integer(X, 16).";

    internal static readonly (string Source, string[] Imports)[] Accept =
    [
        (Decimal, [D.IntegerRange]),
        (Predicate, [D.IntegerRange]),
        (HexDigit, [D.IntegerRange, L.AddCall]),
        (Parse, [D.ParseRadix]),
        ("run(X) when is_integer(X, 2, 1+$Z-$A+10) -> good; run(_) -> bad.", [D.IntegerRange]),
        ("run(X) when X =:= $a -> yes; run(_) -> no.", [])
    ];

    internal static readonly (string Source, string[] Imports)[] Reject =
    [
        (Parse, []),
        (Decimal, []),
        (HexDigit, [D.IntegerRange, L.AddCall, D.ParseRadix]),
        (Predicate, []),
        ("run(X) when is_integer(X, X, 9) -> a; run(_) -> b.", [D.IntegerRange]),
        ("run(X) when is_integer(X, 0, X*2) -> a; run(_) -> b.", [D.IntegerRange, "erlang:*/2"]),
        ("run(X) when is_integer(X, 0, X+X) -> a; run(_) -> b.", [D.IntegerRange, L.AddCall]),
        ("run(X) when is_integer(X, 0, 9223372036854775807+1) -> a; run(_) -> b.", [D.IntegerRange]),
        ("run(X) -> +X.", [])
    ];
}
