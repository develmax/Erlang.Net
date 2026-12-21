namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal void InstallInternalTrace425(ProcessRuntime runtime)
    {
        using var mutation = EnterSourceMutation();
        Apply(_ =>
        {
            bool installed = true;
            foreach (var key in InternalTraceNames.Signatures)
            {
                var full = (InternalTraceNames.Module, key.Function, key.Arity);
                bool same = functions.TryGetValue(full, out var body) && body.Target is InternalTraceBinding binding
                    && ReferenceEquals(binding.Runtime, runtime) && ReferenceEquals(body, binding.Body)
                    && !sourceOwners.ContainsKey(full) && IsNativeEntry(full.Item1, full.Item2, full.Item3);
                if (!same && (functions.ContainsKey(full) || sourceOwners.ContainsKey(full)))
                    throw new InvalidOperationException(InternalTraceNames.Conflict);
                installed &= same;
            }
            if (installed) return;
            // Stage the complete group before atomic native registration.
            var next = InternalTraceNames.Signatures.Select(key =>
                (Key: key, Binding: new InternalTraceBinding(runtime, key.Function, key.Arity))).ToArray();
            InstallPreloaded(target =>
            {
                foreach (var entry in next)
                    target.Register(
                        InternalTraceNames.Module,
                        entry.Key.Function,
                        entry.Key.Arity,
                        entry.Binding.Body
                    );
            });
        });
    }
}
