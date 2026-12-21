namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal void InstallBootstrapEtsReplace420(ProcessRuntime runtime)
    {
        using var mutation = EnterSourceMutation();
        Apply(registry =>
        {
            var key = (EtsReplaceNames.Module, EtsReplaceNames.Function, EtsReplaceNames.Arity);
            if (functions.TryGetValue(key, out ErlangFunction? body) && body.Target is EtsReplaceBinding existing
                && ReferenceEquals(existing.Runtime, runtime) && ReferenceEquals(existing.Body, body)
                && !sourceOwners.ContainsKey(key) && IsNativeEntry(key.Item1, key.Item2, key.Item3)) return;
            if (functions.ContainsKey(key) || sourceOwners.ContainsKey(key)) throw new InvalidOperationException(EtsReplaceNames.Conflict);
            var binding = new EtsReplaceBinding(runtime, this);
            InstallPreloaded(target => target.Register(
                key.Item1,
                key.Item2,
                key.Item3,
                binding.Body
            ));
            if (!IsNativeEntry(key.Item1, key.Item2, key.Item3) || !ReferenceEquals(functions[key], binding.Body))
                throw new InvalidOperationException(EtsReplaceNames.Conflict);
        });
    }
}
