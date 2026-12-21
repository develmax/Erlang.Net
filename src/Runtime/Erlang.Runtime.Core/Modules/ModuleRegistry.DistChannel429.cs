namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal void InstallDistChannel429(ProcessRuntime runtime)
    {
        using var mutation = EnterSourceMutation();
        Apply(_ =>
        {
            var key = (DistChannelNames.Module,
                DistChannelNames.Function, DistChannelNames.Arity);
            if (functions.TryGetValue(key, out var body)
                && body.Target is DistChannelBinding binding
                && ReferenceEquals(binding.Runtime, runtime) && ReferenceEquals(body, binding.Body)
                && !sourceOwners.ContainsKey(key) && IsNativeEntry(key.Item1, key.Item2, key.Item3)) return;
            if (functions.ContainsKey(key) || sourceOwners.ContainsKey(key))
                throw new InvalidOperationException(DistChannelNames.Conflict);
            var next = new DistChannelBinding(runtime);
            InstallPreloaded(target => target.Register(
                key.Item1,
                key.Item2,
                key.Item3,
                next.Body
            ));
            if (!IsNativeEntry(key.Item1, key.Item2, key.Item3) || !ReferenceEquals(functions[key], next.Body))
                throw new InvalidOperationException(DistChannelNames.Conflict);
        });
    }
}
