namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal void InstallDebugSharing425(ProcessRuntime runtime)
    {
        using var mutation = EnterSourceMutation();
        Apply(_ =>
        {
            bool installed = true;
            foreach (var signature in DebugSharingNames.Signatures)
            {
                var key = (DebugSharingNames.Module, signature.Function, signature.Arity);
                bool same = functions.TryGetValue(key, out ErlangFunction? body) && body.Target is DebugSharingBinding binding
                    && ReferenceEquals(binding.Runtime, runtime) && ReferenceEquals(body, binding.Body)
                    && !sourceOwners.ContainsKey(key) && IsNativeEntry(key.Item1, key.Item2, key.Item3);
                if (!same && (functions.ContainsKey(key) || sourceOwners.ContainsKey(key)))
                    throw new InvalidOperationException(DebugSharingNames.Conflict);
                installed &= same;
            }
            if (installed) return;
            var staged = DebugSharingNames.Signatures.Select(signature =>
                (Signature: signature, Binding: new DebugSharingBinding(runtime, signature.Function, signature.Arity))).ToArray();
            InstallPreloaded(registry =>
            {
                foreach (var entry in staged)
                {
                    if (entry.Signature.Function is DebugSharingNames.Flat or DebugSharingNames.Shared)
                        registry.RegisterCanonicalRead507(
                            DebugSharingNames.Module,
                            entry.Signature.Function,
                            entry.Signature.Arity,
                            entry.Binding.Body
                        );
                    else
                        registry.RegisterCanonicalDebugCopy377(entry.Binding);
                }
            });
        });
    }
}
