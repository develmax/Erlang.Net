namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal void InstallBootstrapAtomics413(ProcessRuntime runtime)
    {
        using var mutation = EnterSourceMutation();
        Apply(registry =>
        {
            var key = (AtomicsNames.Internal, AtomicsNames.New, 2);
            if (functions.TryGetValue(key, out ErlangFunction? body)
                && body.Target is AtomicsConstructorBinding existing && ReferenceEquals(existing.Runtime, runtime)
                && ReferenceEquals(existing.Body, body) && !sourceOwners.ContainsKey(key)
                && IsNativeEntry(key.Item1, key.Item2, key.Item3)) return;
            if (functions.ContainsKey(key) || sourceOwners.ContainsKey(key)) throw new InvalidOperationException(AtomicsNames.Conflict);
            var binding = new AtomicsConstructorBinding(runtime, this);
            InstallPreloaded(target => target.RegisterCanonicalRuntimeRead535(
                key.Item1,
                key.Item2,
                key.Item3,
                binding.Body
            ));
            if (!IsNativeEntry(key.Item1, key.Item2, key.Item3) || !ReferenceEquals(functions[key], binding.Body))
                throw new InvalidOperationException(AtomicsNames.Conflict);
        });
    }
}
