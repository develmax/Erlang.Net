namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal void InstallInternalSystemTasks428(ProcessRuntime runtime)
    {
        using var mutation = EnterSourceMutation();
        Apply(_ =>
        {
            foreach (var signature in SystemTaskNames.Signatures)
            {
                var key = (SystemTaskNames.Module, signature.Function, signature.Arity);
                if (functions.TryGetValue(key, out var body))
                {
                    bool authentic = body.Target is InternalSystemTaskBinding binding
                        && ReferenceEquals(binding.Runtime, runtime) && ReferenceEquals(binding.Body, body)
                        && binding.Function == signature.Function && binding.Arity == signature.Arity;
                    authentic |= signature.Function == InternalGarbageCollectionNames.Function
                        && body.Target is InternalGarbageCollectionBinding gc
                        && ReferenceEquals(gc.Runtime, runtime) && ReferenceEquals(gc.Body, body);
                    if (authentic && !sourceOwners.ContainsKey(key) && IsNativeEntry(key.Item1, key.Item2, key.Item3)) continue;
                    throw new InvalidOperationException(InternalGarbageCollectionNames.Conflict);
                }
                if (sourceOwners.ContainsKey(key)) throw new InvalidOperationException(InternalGarbageCollectionNames.Conflict);
                ErlangFunction next = signature.Function == InternalGarbageCollectionNames.Function
                    ? new InternalGarbageCollectionBinding(runtime).Body
                    : new InternalSystemTaskBinding(runtime, signature.Function, signature.Arity).Body;
                InstallPreloaded(target => target.Register(
                    key.Item1,
                    key.Item2,
                    key.Item3,
                    next
                ));
                if (!IsNativeEntry(key.Item1, key.Item2, key.Item3) || !ReferenceEquals(functions[key], next))
                    throw new InvalidOperationException(InternalGarbageCollectionNames.Conflict);
            }
        });
    }
}
