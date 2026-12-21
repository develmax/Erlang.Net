namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal void InstallDebugCode427(ProcessRuntime runtime)
    {
        using var mutation = EnterSourceMutation();
        Apply(_ =>
        {
            bool installed = true;
            foreach (var signature in DebugCodeNames.Signatures)
            {
                var key = (DebugCodeNames.Module, signature.Function, signature.Arity);
                bool same = functions.TryGetValue(key, out ErlangFunction? body) && body.Target is DebugCodeBinding binding
                    && ReferenceEquals(binding.Runtime, runtime) && ReferenceEquals(body, binding.Body)
                    && !sourceOwners.ContainsKey(key) && IsNativeEntry(key.Item1, key.Item2, key.Item3);
                if (!same && (functions.ContainsKey(key) || sourceOwners.ContainsKey(key))) throw new InvalidOperationException(DebugCodeNames.Conflict);
                installed &= same;
            }
            if (installed) return;
            var staged = DebugCodeNames.Signatures.Select(signature =>
                (Signature: signature, Binding: new DebugCodeBinding(runtime, signature.Function, signature.Arity))).ToArray();
            InstallPreloaded(registry =>
            {
                foreach (var entry in staged)
                    registry.Register(
                        DebugCodeNames.Module,
                        entry.Signature.Function,
                        entry.Signature.Arity,
                        entry.Binding.Body
                    );
            });
        });
    }
}
