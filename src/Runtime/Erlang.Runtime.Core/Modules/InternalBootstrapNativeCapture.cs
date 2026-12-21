namespace Erlang;

// Real installer-backed primitives may be captured privately before any public
// native provider publication. This never registers or synthesizes a body.
internal static class InternalBootstrapNativeCapture
{
    internal static bool TryCapture(
        ProcessRuntime? owner,
        ModuleRegistry registry,
        string module,
        string function,
        int arity,
        out ErlangFunction body,
        out OwnedBindingKind kind
    )
    {
        body = null!;
        kind = OwnedBindingKind.Opaque;
        if (owner is null || !ReferenceEquals(owner.Modules, registry))
            return false;
        if (module == AtomicsNames.Internal && function == AtomicsNames.New && arity == 2)
        {
            if (!NativeWordLayout.Supported)
                return false;
            var constructor = new AtomicsConstructorBinding(owner, registry);
            body = constructor.Body;
            // Exactly the real constructor delegate and owning registry, matching
            // its genuine public installer. No other bootstrap family is upgraded.
            kind = OwnedBindingKind.RuntimeRead535;

            return true;
        }
        if (module == InternalPortNames.Module && InternalPortNames.Signatures.Contains((function, arity)))
        {
            body = new InternalPortBinding(owner, function, arity).Body;

            return true;
        }
        if (module == SystemTaskNames.Module && SystemTaskNames.Signatures.Contains((function, arity)))
        {
            body = function == InternalGarbageCollectionNames.Function
                ? new InternalGarbageCollectionBinding(owner).Body
                : new InternalSystemTaskBinding(owner, function, arity).Body;

            return true;
        }
        if (module == RuntimeBootstrapFileNames.InternalModule && (function, arity) is
            (RuntimeBootstrapFileNames.IsSystemProcess, 1) or (RuntimeBootstrapFileNames.SpawnSystemProcess, 3))
        {
            body = new InternalSystemProcessPrimitiveBinding(
                owner,
                registry,
                function,
                arity
            ).Body;

            return true;
        }
        if (module == EtsInspectionNames.Module && EtsInspectionNames.Signatures.Contains((function, arity)))
        {
            body = new EtsInspectionBinding(owner, registry, (function, arity)).Body;

            return true;
        }
        if (module == RuntimeBootstrapSchedulerNames.Module
            && function == RuntimeBootstrapSchedulerNames.Function && arity == RuntimeBootstrapSchedulerNames.Arity)
        {
            body = new RuntimeBootstrapSchedulerBinding(owner, registry).Body;

            return true;
        }

        return false;
    }
}
