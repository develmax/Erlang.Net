using static Erlang.Tests.LoaderContractNames;

namespace Erlang.Tests;

internal sealed record LoaderContractPart(string Label, string[] Names, int Observations)
{
    internal static readonly LoaderContractPart[] Parts =
    [
        new("paths-and-archive-requests", ["paths","startup",RawGroup,"search"], 119),
        new("direct-primitives-and-cache", [DirectGroup,"caching"], 78),
        new("callbacks-and-primary", [Modules, MainArchive], 48)
    ];

    internal bool Includes(TupleTerm entry) => Names.Contains(((Atom)entry.Items[0]).Name, StringComparer.Ordinal);

    internal static void Check(TupleTerm[] scenarios)
    {
        LoaderContract.Require(scenarios.Length == Scenarios.Length && Scenarios.Sum() == Count);
        LoaderContract.Require(Parts.SelectMany(part => part.Names)
            .SequenceEqual(scenarios.Select(row => ((Atom)row.Items[0]).Name)));
        LoaderContract.Require(Parts.Sum(part => part.Observations) == Count);
        for (int index = 0; index < scenarios.Length; ++index)
            LoaderContract.Require(Cons.Items(scenarios[index].Items[1]).Count() == Scenarios[index]);
        foreach (var part in Parts)
            LoaderContract.Require(scenarios.Where(part.Includes).Sum(row => Cons.Items(row.Items[1]).Count()) == part.Observations);
    }
}
