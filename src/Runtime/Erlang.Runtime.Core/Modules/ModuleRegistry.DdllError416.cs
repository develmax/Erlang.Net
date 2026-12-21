namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal void InstallDdllError416(ProcessRuntime runtime)
    {
        using var mutation = EnterSourceMutation();
        Apply(_ =>
        {
            var key = (DdllErrorNames.ModuleName, DdllErrorNames.Function, 1);
            if (functions.TryGetValue(key, out var body) && body.Target is DdllErrorBinding binding
                && ReferenceEquals(binding.Runtime, runtime) && ReferenceEquals(binding.Body, body)
                && !sourceOwners.ContainsKey(key) && IsNativeEntry(key.Item1, key.Item2, key.Item3)) return;
            if (functions.ContainsKey(key) || sourceOwners.ContainsKey(key))
                throw new InvalidOperationException(DdllErrorNames.Conflict);
            var next = new DdllErrorBinding(runtime);
            InstallPreloaded(target => target.Register(
                key.Item1,
                key.Item2,
                key.Item3,
                next.Body
            ));
            if (!IsNativeEntry(key.Item1, key.Item2, key.Item3) || !ReferenceEquals(functions[key], next.Body))
                throw new InvalidOperationException(DdllErrorNames.Conflict);
        });
    }
}
