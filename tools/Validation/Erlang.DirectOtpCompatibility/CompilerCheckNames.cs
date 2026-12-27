internal static class CompilerCheckNames
{
    internal const string Run = "--compiler";
    internal const string Ambient = "--compiler-ambient";
    internal const string Graph = "graph";
    internal static readonly string[] GraphAtoms = ["c", "b", "a", "d", "e"];
    internal const string GraphFold = "graph_fold";
    internal const string FoldVertices = "fold_vertices";
    internal const string Maps = "maps";
    internal const string Put = "put";
    internal const int PutArity = 3;
    internal const string Pretty = "prettypr";
    internal const string Fingerprint = "00016870FDE2A4BD08A2966EC97D5D43";
    internal const int ClosureIndex = 0;
    internal const int ClosureArity = 2;
    internal const int Modules = 2;
    internal const int Entries = 83;
    internal const int Cases = 3297;

    internal static bool Expected(string module, string[] dependencies) => module switch
    {
        Graph => dependencies is ["erlang", "lists", Maps, "ordsets", "queue", "sets"],
        Pretty => dependencies is ["erlang", "lists"],
        _ => false
    };
}
