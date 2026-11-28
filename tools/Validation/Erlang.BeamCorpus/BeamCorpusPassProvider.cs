using System.Reflection;
using System.Runtime.ExceptionServices;
using Erlang.Compiler;

internal static class BeamCorpusPassProvider
{
    private const int ConstructionStackBytes = 32 * 1024 * 1024;

    internal static IReadOnlyList<ModuleDefinition> Load(string path)
    {
        ModuleDefinition[] modules = [];
        ExceptionDispatchInfo? failure = null;
        // Generated definitions can contain deep expression trees. Initialize
        // them once on an isolated thread before any comparison workers run.
        var loader = new Thread(
            () =>
        {
            try
            {
                modules = Assembly.LoadFrom(path).GetTypes()
                    .Where(type => type.Namespace == "Erlang.Generated")
                    .Select(type => type.GetProperty("Definition", BindingFlags.Public | BindingFlags.Static)?.GetValue(null))
                    .OfType<ModuleDefinition>()
                    .ToArray();
            }
            catch (Exception error)
            {
                failure = ExceptionDispatchInfo.Capture(error);
            }
        },
            ConstructionStackBytes
        );
        loader.Start();
        loader.Join();
        failure?.Throw();

        return modules;
    }
}
