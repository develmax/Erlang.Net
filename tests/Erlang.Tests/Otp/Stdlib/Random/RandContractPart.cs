namespace Erlang.Tests;

internal sealed record RandContractPart(
    string Label,
    string[] Series,
    int Groups,
    int Cases,
    int Errors
)
{
    // Fresh actors for independent OTP series. No series may be skipped or repeated.
    internal static readonly RandContractPart[] Parts =
    [
        new(
            "legacy",
            ["exs64", "exsplus"],
            6,
            210,
            46
        ),
        new(
            "pairs",
            ["exsp", "exsss", "exrop"],
            9,
            315,
            66
        ),
        new(
            "xorshift1024",
            ["exs1024","exs1024s"],
            6,
            210,
            42
        ),
        new(
            "rotate-and-default",
            ["exro928ss","dummy","default"],
            9,
            311,
            64
        ),
        new(
            "helpers",
            ["misc"],
            1,
            124,
            49
        ),
        new(
            "jump-20",
            ["jump20"],
            1,
            5,
            2
        ),
        new(
            "jump-512",
            ["jump512"],
            1,
            5,
            2
        ),
        new(
            "callbacks-and-normal",
            ["custom","normal"],
            2,
            310,
            21
        ),
        new(
            "formatting",
            ["numbers","format"],
            2,
            45,
            6
        )
    ];

    internal bool Includes(Term key)
    {
        var label = key is TupleTerm pair ? (Atom)pair.Items[0] : (Atom)key;

        return Series.Contains(label.Name, StringComparer.Ordinal);
    }

    internal static void Validate(IEnumerable<Term> entries)
    {
        RandContract.Require(Parts.Sum(part => part.Groups) == RandContractNames.Groups);
        RandContract.Require(Parts.Sum(part => part.Cases) == RandContractNames.Cases);
        RandContract.Require(Parts.Sum(part => part.Errors) == RandContractNames.Exceptions);
        foreach (TupleTerm item in entries)
            RandContract.Require(Parts.Count(part => part.Includes(item.Items[0])) == 1);
    }
}
