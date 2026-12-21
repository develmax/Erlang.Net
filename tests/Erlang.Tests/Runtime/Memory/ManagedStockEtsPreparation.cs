using System.Security.Cryptography;

namespace Erlang.Tests;

internal static class ManagedStockEtsPreparation
{
    internal static PreparedBeamImage Prepare(
        ProcessRuntime runtime,
        ModuleRegistry registry,
        ManagedBatchImage image,
        byte[] originalBeam,
        string[] dependencies
    )
    {
        if (image.Module != ManagedStockEtsNames.Module
            || Convert.ToHexString(SHA256.HashData(originalBeam)) != image.Sha256)
            throw new InvalidDataException(ManagedStockEtsNames.ImageMismatch);

        // Whole original libraries require the existing native catalog before
        // any source wrappers are published. This includes the full ETS kernel.
        RuntimeNativePrimitiveProviders.RegisterCatalog(runtime, registry);
        PreparedBeamImage prepared = registry.PrepareBeam(originalBeam, new BeamDependencySelection(dependencies));
        if (prepared.Name != ManagedStockEtsNames.Module || prepared.OriginalBeamSha256 != image.Sha256)
            throw new InvalidDataException(ManagedStockEtsNames.ImageMismatch);

        return prepared;
    }
}
