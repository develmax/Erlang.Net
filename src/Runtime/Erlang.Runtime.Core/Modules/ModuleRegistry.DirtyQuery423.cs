namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal void InstallDirtyQuery423(ProcessRuntime runtime)
    {
        using var mutation = EnterSourceMutation();
        Apply(_ =>
        {
            var key = (DirtyQueryNames.Module, DirtyQueryNames.Function, DirtyQueryNames.Arity);
            if (functions.TryGetValue(key, out var body) && body.Target is DirtyQueryBinding binding
                && ReferenceEquals(binding.Runtime, runtime) && ReferenceEquals(body, binding.Body)
                && !sourceOwners.ContainsKey(key) && IsNativeEntry(key.Item1, key.Item2, key.Item3)) return;
            if (functions.ContainsKey(key) || sourceOwners.ContainsKey(key)) throw new InvalidOperationException(DirtyQueryNames.Conflict);
            var next = new DirtyQueryBinding(runtime);
            InstallPreloaded(target => target.Register(
                key.Item1,
                key.Item2,
                key.Item3,
                next.Body
            ));
            if (!IsNativeEntry(key.Item1, key.Item2, key.Item3) || !ReferenceEquals(functions[key], next.Body))
                throw new InvalidOperationException(DirtyQueryNames.Conflict);
        });
    }
}
