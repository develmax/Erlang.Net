namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal void InstallCheckProcessCode423(ProcessRuntime runtime)
    {
        using var mutation = EnterSourceMutation();
        Apply(_ =>
        {
            var key = (CheckProcessCodeNames.Module, CheckProcessCodeNames.Function, CheckProcessCodeNames.Arity);
            if (functions.TryGetValue(key, out var body) && body.Target is CheckProcessCodeBinding binding
                && ReferenceEquals(binding.Runtime, runtime) && ReferenceEquals(body, binding.Body)
                && !sourceOwners.ContainsKey(key) && IsNativeEntry(key.Item1, key.Item2, key.Item3)) return;
            if (functions.ContainsKey(key) || sourceOwners.ContainsKey(key)) throw new InvalidOperationException(CheckProcessCodeNames.Conflict);
            var next = new CheckProcessCodeBinding(runtime);
            InstallPreloaded(target => target.Register(
                key.Item1,
                key.Item2,
                key.Item3,
                next.Body
            ));
            if (!IsNativeEntry(key.Item1, key.Item2, key.Item3) || !ReferenceEquals(functions[key], next.Body))
                throw new InvalidOperationException(CheckProcessCodeNames.Conflict);
        });
    }
}
