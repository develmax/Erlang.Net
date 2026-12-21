namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal void InstallDebugDispatch432(ProcessRuntime runtime)
    {
        using var mutation = EnterSourceMutation();
        Apply(_ =>
        {
            bool installed = true;
            foreach (var signature in DebugDispatchNames.Signatures)
            {
                var key = (DebugDispatchNames.Module, signature.Function, signature.Arity);
                bool same = functions.TryGetValue(key, out ErlangFunction? body) && body.Target is DebugDispatchBinding binding
                    && ReferenceEquals(binding.Runtime, runtime) && ReferenceEquals(body, binding.Body)
                    && !sourceOwners.ContainsKey(key) && IsNativeEntry(key.Item1, key.Item2, key.Item3);
                if (!same && (functions.ContainsKey(key) || sourceOwners.ContainsKey(key)))
                    throw new InvalidOperationException(DebugDispatchNames.Conflict);
                installed &= same;
            }
            if (installed) return;
            var staged = DebugDispatchNames.Signatures.Select(signature =>
                (Signature: signature, Binding: new DebugDispatchBinding(runtime, signature.Function, signature.Arity))).ToArray();
            InstallPreloaded(registry =>
            {
                foreach (var entry in staged)
                    registry.Register(
                        DebugDispatchNames.Module,
                        entry.Signature.Function,
                        entry.Signature.Arity,
                        entry.Binding.Body
                    );
            });
        });
    }
}
