namespace Erlang;

public sealed partial class ModuleRegistry
{
    private bool managedErtsInternalLibrary;
    internal bool HasManagedErtsInternalLibrary => managedErtsInternalLibrary;

    internal FunctionTerm CreateErtsInternalResumeAction(ProcessContext context, Term reference)
    {
        var identity = context.Runtime.ManagedOnly
            ? ErtsInternalResumeRecipe.PinnedIdentity()
            : ResumeIdentityFromImage();

        return new ErtsInternalResumeRecipe(context.Runtime.Functions, identity).Rebind([context.Self, reference]);
    }

    private LocalFunctionIdentity ResumeIdentityFromImage()
    {
        PreparedBeamImage image = statisticsTrapPrivateImage ?? throw new InvalidOperationException(StatisticsTrapNames.InvalidImage);
        var entry = image.Code.Lambdas.Select((lambda, index) => (lambda, index)).Single(entry =>
            image.Code.Structure.Atoms[entry.lambda.FunctionAtomIndex] == ErtsInternalResumeRecipe.Function);

        return new LocalFunctionIdentity(
            Term.A(ErtsInternalContract.Module),
            Term.A(ErtsInternalResumeRecipe.Function),
            entry.lambda.StoredIndex,
            entry.lambda.OldUniqueness,
            image.Descriptor.Fingerprint,
            entry.index
        );
    }

    private IReadOnlyDictionary<(string Function, int Arity), ErlangFunction> ErtsInternalPrimitives()
    {
        if (owningRuntime is { ManagedOnly: true })
            return CaptureNativePrimitives(NativeBuiltinCatalog.ErtsInternalEntries, null);

        lock (statisticsTrapGate)
        {
            var image = statisticsTrapPrivateImage ?? throw new InvalidOperationException(StatisticsTrapNames.InvalidImage);

            return image.ExecutionIdentity.NativePrimitives;
        }
    }

    internal void InstallErtsInternalLibrary(bool managed)
    {
        var primitives = ErtsInternalPrimitives();
        InstallPreloaded(registry =>
        {
            foreach (var entry in primitives)
            {
                if (registry.HasExport(ErtsInternalContract.Module, entry.Key.Function, entry.Key.Arity))
                {
                    continue;
                }
                registry.Register(
                    ErtsInternalContract.Module,
                    entry.Key.Function,
                    entry.Key.Arity,
                    entry.Value
                );
            }
        });
        if (managed)
        {
            foreach (var export in ErtsInternalContract.LibraryExports)
            {
                var key = (ErtsInternalContract.Module, export.Function, export.Arity);
                if (!functions.ContainsKey(key))
                {
                    continue;
                }
                // Only the two bootstrap compiler intrinsics are replaceable.
                // A caller-installed library must never be silently displaced.
                if (!MapNativeBridge.IsCompilerHelper(key.Module, key.Function, key.Arity)
                    || !IsRuntimeIntrinsic(key.Module, key.Function, key.Arity))
                {
                    throw StartupOwnerFailure(ErtsInternalContract.Module);
                }
                functions.Remove(key);
                intrinsicBindings.Remove(key);
                runtimeErrorBindings.Remove(key);
                ownedBindings507.Remove(key);
            }
            ErtsInternalLibrary.Register(this);
            managedErtsInternalLibrary = true;
        }
    }
}
