namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal bool IsNativeEntry(string module, string function, int arity)
    {
        lock (gate)
        {
            var signature = (module, function, arity);
            if (codeImages.GetValueOrDefault(module)?.ClrPrimitives is { } primitives
                && primitives.TryGetValue((function, arity), out var primitive)
                && ReferenceEquals(functions.GetValueOrDefault(signature), primitive))
                return true;
            if (sourceOwners.GetValueOrDefault(signature) is PreparedBeamImage prepared
                && ReferenceEquals(codeImages.GetValueOrDefault(module), prepared.ExecutionIdentity.Image))
                return prepared.ExecutionIdentity.NativePrimitives.ContainsKey((function, arity));

            return !sourceOwners.ContainsKey(signature)
                && runtimeErrorBindings.TryGetValue(signature, out var binding)
                && binding.Native
                && functions.TryGetValue(signature, out var body)
                && ReferenceEquals(binding.Body, body)
                && ReferenceEquals(binding.Image, codeImages.GetValueOrDefault(module));
        }
    }
}
