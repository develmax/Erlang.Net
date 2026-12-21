namespace Erlang.Tests;

internal static class StandardBootPersistentPreparation
{
    internal static PreparedBeamImage Prepare(ModuleRegistry registry, BeamDependencySelection dependencies)
    {
        byte[] bytes = NativeProviderAccess.Resource(PersistentNativeNames.Image);
        PreparedBeamImage image = registry.PrepareBeam(bytes, dependencies);
        StandardBootOriginalAccess.Require(image.Name == PersistentNativeNames.Module
            && image.NativePrimitiveExports.Count == PersistentNativeNames.NativeCount
            && PersistentNativeNames.Signatures.All(signature => image.NativePrimitiveExports.Contains(signature)));

        return image;
    }

    internal static PreparedBeamImage Prepare171(ModuleRegistry registry, BeamDependencySelection dependencies, global::Erlang.Tests.PreparedBeamFixtureScope scope)
    {
        byte[] bytes = NativeProviderAccess.Resource(PersistentNativeNames.Image);
        PreparedBeamImage image = scope.Prepare(() => registry.PrepareBeam(bytes, dependencies));
        StandardBootOriginalAccess.Require(image.Name == PersistentNativeNames.Module
            && image.NativePrimitiveExports.Count == PersistentNativeNames.NativeCount
            && PersistentNativeNames.Signatures.All(signature => image.NativePrimitiveExports.Contains(signature)));

        return image;
    }
}
