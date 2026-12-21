namespace Erlang.Tests;

internal static class DebugUnalignedOriginalPreparation
{
    internal static PreparedBeamImage Prepare(ModuleRegistry registry, BeamDependencySelection dependencies)
    {
        PreparedBeamImage image = registry.PrepareBeam(DebugUnalignedOriginalAccess.Resource(DebugUnalignedOriginalNames.FacetBeam), dependencies);
        DebugUnalignedOriginalAccess.Require(image.Name == DebugUnalignedOriginalNames.Debug && image.NativePrimitiveExports.Count == DebugUnalignedOriginalNames.Signatures.Length);
        foreach (var s in DebugUnalignedOriginalNames.Signatures) DebugUnalignedOriginalAccess.Require(image.NativePrimitiveExports.Contains(new BeamFunctionSignature(s.Function, s.Arity)));

        return image;
    }

    internal static void AssertPublished(ModuleRegistry registry, PreparedBeamImage image)
    {
        var exports = registry.Exports.Where(e => e.Module == DebugUnalignedOriginalNames.Debug).ToArray();
        DebugUnalignedOriginalAccess.Require(exports.Length == 3);
        foreach (var e in exports) DebugUnalignedOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(e.Module, e.Function, e.Arity), image));
    }

    internal static PreparedBeamImage Prepare171(ModuleRegistry registry, BeamDependencySelection dependencies, global::Erlang.Tests.PreparedBeamFixtureScope scope)
    {
        PreparedBeamImage image = scope.Prepare(() => registry.PrepareBeam(DebugUnalignedOriginalAccess.Resource(DebugUnalignedOriginalNames.FacetBeam), dependencies));
        DebugUnalignedOriginalAccess.Require(image.Name == DebugUnalignedOriginalNames.Debug && image.NativePrimitiveExports.Count == DebugUnalignedOriginalNames.Signatures.Length);
        foreach (var s in DebugUnalignedOriginalNames.Signatures) DebugUnalignedOriginalAccess.Require(image.NativePrimitiveExports.Contains(new BeamFunctionSignature(s.Function, s.Arity)));

        return image;
    }
}
