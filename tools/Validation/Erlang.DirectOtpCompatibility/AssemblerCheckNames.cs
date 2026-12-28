internal static class AssemblerCheckNames
{
    internal const string Run = "--assembler";
    internal const string Module = "beam_dict";
    internal const string Fingerprint = "42D43C86357AA5D68C75A4030710E0B7";
    internal const int ClosureArity = 3;
    internal const int ClosureIndex = 0;
    internal const int Modules = 2;
    internal const int Entries = 52;
    internal const int Cases = 852;
    internal const string Relations = "sofs";
    internal const string Digraph = "digraph";
    internal static readonly string[] GraphDependencies = [DirectCheckNames.ErlangModule, "ets", DirectCheckNames.Lists, "queue"];

    internal static bool Expected(string module, string[] dependencies)
        => TypeCheckNames.Expected(module, dependencies) || module == Module
            && dependencies is [TypeCheckNames.Module, "binary", DirectCheckNames.ErlangModule, "gb_trees", DirectCheckNames.Lists, "maps", Relations];
}
