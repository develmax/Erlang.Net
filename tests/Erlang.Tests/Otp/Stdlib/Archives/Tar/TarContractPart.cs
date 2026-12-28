using static Erlang.Tests.TarContractNames;

namespace Erlang.Tests;

internal sealed record TarContractPart(string Label, string[] Names, int Observations)
{
    internal static readonly TarContractPart[] Parts =
    [
        new("exports-and-errors", [Interface, Messages], 66),
        new("read", [Reading], 29),
        new("blocks", [Blocks], 64),
        new("extensions", [Extended, Sparse], 48),
        new("write", [Writer, Callback], 35),
        new("files", [Disk, Paths, Device], 37)
    ];

    internal bool Includes(TupleTerm scenario)
        => Names.Contains(((Atom)scenario.Items[0]).Name, StringComparer.Ordinal);

    internal static void Validate(TupleTerm[] entries)
    {
        TarContract.Require(entries.Length == Groups);
        TarContract.Require(Parts.Sum(part => part.Observations) == Count);
        TarContract.Require(Parts.SelectMany(part => part.Names)
            .SequenceEqual(entries.Select(entry => ((Atom)entry.Items[0]).Name)));
        foreach (var part in Parts)
        {
            var selected = entries.Where(part.Includes);
            TarContract.Require(selected.Sum(entry => Cons.Items(entry.Items[1]).Count()) == part.Observations);
        }
    }
}
