namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal void InstallHamtMap430(ProcessRuntime runtime)
    {
        using var mutation = EnterSourceMutation();
        Apply(_ =>
        {
            bool installed = true;
            foreach (var key in HamtNativeNames.Signatures)
            {
                bool same = functions.TryGetValue(key, out var body) && body.Target is HamtMapBinding binding
                    && ReferenceEquals(binding.Runtime, runtime) && ReferenceEquals(body, binding.Body)
                    && !sourceOwners.ContainsKey(key) && IsNativeEntry(key.Module, key.Function, key.Arity);
                if (!same && (functions.ContainsKey(key) || sourceOwners.ContainsKey(key)))
                    throw new InvalidOperationException(HamtNativeNames.Conflict);
                installed &= same;
            }
            if (installed) return;
            var staged = HamtNativeNames.Signatures.Select(key =>
                (Key: key, Binding: new HamtMapBinding(
                    runtime,
                    key.Module,
                    key.Function,
                    key.Arity
                ))).ToArray();
            InstallPreloaded(target =>
            {
                foreach (var row in staged)
                {
                    if (row.Key.Function == HamtNativeNames.Children)
                        target.RegisterCanonicalRead507(
                            row.Key.Module,
                            row.Key.Function,
                            row.Key.Arity,
                            row.Binding.Body
                        );
                    else
                        target.Register(
                            row.Key.Module,
                            row.Key.Function,
                            row.Key.Arity,
                            row.Binding.Body
                        );
                }
            });
        });
    }
}
