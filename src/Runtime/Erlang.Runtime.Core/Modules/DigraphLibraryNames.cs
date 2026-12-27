namespace Erlang;

internal static class DigraphLibraryNames
{
    internal const string Graph = "digraph";
    internal const string Utilities = "digraph_utils";

    internal static readonly string[] GraphDependencies =
    [
        ErlangModuleNames.Module,
        RuntimeEtsFacetNames.Module,
        ListModuleNames.Module,
        QueueModuleNames.Module
    ];

    internal static readonly string[] UtilityDependencies =
    [
        Graph,
        ErlangModuleNames.Module,
        RuntimeEtsFacetNames.Module,
        ListModuleNames.Module,
        SetsNames.Module
    ];
}
