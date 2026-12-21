namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal void InstallDistributionProfile429(ProcessRuntime runtime)
    {
        using var mutation = EnterSourceMutation();
        Apply(_ =>
        {
            var key = (InternalDistributionProfileNames.Module,
                InternalDistributionProfileNames.Function, InternalDistributionProfileNames.Arity);
            if (functions.TryGetValue(key, out var body)
                && body.Target is InternalDistributionProfileBinding binding
                && ReferenceEquals(binding.Runtime, runtime) && ReferenceEquals(body, binding.Body)
                && !sourceOwners.ContainsKey(key) && IsNativeEntry(key.Item1, key.Item2, key.Item3)) return;
            if (functions.ContainsKey(key) || sourceOwners.ContainsKey(key))
                throw new InvalidOperationException(InternalDistributionProfileNames.Conflict);
            var next = new InternalDistributionProfileBinding(runtime);
            InstallPreloaded(target => target.Register(
                key.Item1,
                key.Item2,
                key.Item3,
                next.Body
            ));
            if (!IsNativeEntry(key.Item1, key.Item2, key.Item3) || !ReferenceEquals(functions[key], next.Body))
                throw new InvalidOperationException(InternalDistributionProfileNames.Conflict);
        });
    }
}
