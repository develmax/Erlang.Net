using Erlang;
using static AssemblerCheckNames;

internal static class AssemblerReplay
{
    internal static void AddHost(
        LinkedCheckModule[] modules,
        HashSet<string> declared,
        List<RuntimeModuleSelection> options
    )
    {
        declared.ExceptWith(modules.Select(row => row.Base.Name));
        if (!declared.Remove(Relations))
            return;

        options.Add(RuntimeModuleSelection.Managed(Relations, [Digraph]));
        options.Add(RuntimeModuleSelection.Managed(Digraph, GraphDependencies));
        declared.UnionWith(GraphDependencies);
    }
}
