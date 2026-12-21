namespace Erlang;

public sealed partial class ModuleRegistry
{
    internal void RequireRegexRegistrationCaller411() => RequireAsyncSourceCaller();

    internal void InstallRegexProvider411(ProcessRuntime runtime, RuntimeRegexEngine411 engine)
    {
        if (!ReferenceEquals(owningRuntime, runtime) || !ReferenceEquals(engine.Owner413, runtime)) throw new ArgumentException(ReNames.Foreign);
        runtime.RequireNativePrimitiveRegistration();
        var bodies = engine.CreateBodies();
        using var source = EnterSourceMutation();
        Apply(_ =>
        {
            InstallNativeProvider(ReNames.Module, RuntimeNativePrimitives.RegexCore411, bodies);
            // Publication provenance is independent of the execution default.
            foreach (var signature in ReFacetNames.Signatures)
            {
                var key = (Module: ReNames.Module, signature.Function, signature.Arity);
                if (!IsCurrentNativeProviderEntry(key, RuntimeNativePrimitives.RegexCore411, native: true)
                    || sourceOwners.ContainsKey(key)
                    || functions[key].Target is not ReNativeBinding binding || !ReferenceEquals(binding.Engine, engine))
                    throw new InvalidOperationException(ReMagicNames.Invalid);
                // Exact body and image captured once by the existing policy.
                // Public replacement/re-registration clears this provenance.
                ownedBindings507[key] = new(
                    functions[key],
                    codeImages[key.Module],
                    null,
                    OwnedBindingKind.RuntimeRead535
                );
            }
        });
    }
}
