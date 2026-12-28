using static Erlang.Tests.ZipContractNames;

namespace Erlang.Tests;

internal sealed record ZipContractPart(string Label, string[] Names, int Observations)
{
    // Each original-image test owns complete OTP series. Replay without a
    // part still runs the entire ordered contract and compares the raw ETF.
    internal static readonly ZipContractPart[] Parts =
    [
        new("directory-and-errors", [Direct, List, Headers], 102),
        new("create", [Create], 61),
        new("extract-and-fold", [Extract, Filter, Fold, Disk], 42),
        new("server-and-io", [Server, Callbacks, Device], 74)
    ];

    internal bool Includes(TupleTerm scenario)
        => Names.Contains(((Atom)scenario.Items[0]).Name, StringComparer.Ordinal);

    internal static void Validate(TupleTerm[] entries)
    {
        ZipContract.Require(entries.Length == Groups);
        ZipContract.Require(Parts.Sum(part => part.Names.Length) == Groups);
        ZipContract.Require(Parts.Sum(part => part.Observations) == Count);
        foreach (var item in entries)
            ZipContract.Require(Parts.Count(part => part.Includes(item)) == 1);
        foreach (var part in Parts)
        {
            var selected = entries.Where(part.Includes).ToArray();
            ZipContract.Require(selected.Select(entry => ((Atom)entry.Items[0]).Name).SequenceEqual(part.Names));
            ZipContract.Require(selected.Sum(entry => Cons.Items(entry.Items[1]).Count()) == part.Observations);
        }
    }
}
