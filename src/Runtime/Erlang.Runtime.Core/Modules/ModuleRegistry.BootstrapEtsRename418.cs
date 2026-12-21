namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal void InstallBootstrapEtsRename418(ProcessRuntime runtime)
    {
        using var mutation = EnterSourceMutation();
        Apply(registry =>
        {
            var key = (EtsRenameNames.Module, EtsRenameNames.Rename, EtsRenameNames.Arity);
            if (functions.TryGetValue(key, out ErlangFunction? body) && body.Target is EtsRenameBinding existing
                && ReferenceEquals(existing.Runtime, runtime) && ReferenceEquals(existing.Body, body)
                && !sourceOwners.ContainsKey(key) && IsNativeEntry(key.Item1, key.Item2, key.Item3)) return;
            if (functions.ContainsKey(key) || sourceOwners.ContainsKey(key)) throw new InvalidOperationException(EtsRenameNames.Conflict);
            var binding = new EtsRenameBinding(runtime, this);
            InstallPreloaded(target => target.Register(
                key.Item1,
                key.Item2,
                key.Item3,
                binding.Body
            ));
            if (!IsNativeEntry(key.Item1, key.Item2, key.Item3) || !ReferenceEquals(functions[key], binding.Body))
                throw new InvalidOperationException(EtsRenameNames.Conflict);
        });
    }
}
