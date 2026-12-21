namespace Erlang;

public sealed partial class ModuleRegistry
{
    private bool TryCaptureRegex413(
        string module,
        string function,
        int arity,
        out ErlangFunction body
    )
    {
        var prerequisite = (ReNames.Module, ReFacetNames.Compile, 2);
        bool signature = arity == 2 && function == ReExtendedNames.Inspect
            || arity == 1 && function == ReExtendedNames.Import
            || arity == 4 && function == ReExtendedNames.InternalRun;
        if (module == ReNames.Module && signature && owningRuntime is not null
            && IsNativeEntry(prerequisite.Item1, prerequisite.Item2, prerequisite.Item3)
            && !sourceOwners.ContainsKey(prerequisite)
            && functions.TryGetValue(prerequisite, out var installed)
            && installed.Target is ReNativeBinding binding
            && ReferenceEquals(installed, binding.Body)
            && ReferenceEquals(binding.Engine.Owner413, owningRuntime))
        {
            body = new ReNativeBinding(binding.Engine, (function, arity)).Body;

            return true;
        }
        body = null!;

        return false;
    }
}
