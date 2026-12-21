namespace Erlang.Tests;

internal static class DebugSameOriginalPreparation
{
    internal static PreparedBeamImage Prepare(ModuleRegistry registry, BeamDependencySelection dependencies)
    {
        PreparedBeamImage image = registry.PrepareBeam(DebugSameOriginalAccess.Resource(DebugSameOriginalNames.FacetBeam), dependencies);
        DebugSameOriginalAccess.Require(image.Name == DebugSameOriginalNames.Debug && image.NativePrimitiveExports.Count == DebugSameOriginalNames.Signatures.Length);
        foreach (var s in DebugSameOriginalNames.Signatures) DebugSameOriginalAccess.Require(image.NativePrimitiveExports.Contains(new BeamFunctionSignature(s.Function, s.Arity)));

        return image;
    }

    internal static void AssertPublished(ModuleRegistry registry, PreparedBeamImage image)
    {
        var exports = registry.Exports.Where(e => e.Module == DebugSameOriginalNames.Debug).ToArray();
        DebugSameOriginalAccess.Require(exports.Length == 3);
        foreach (var e in exports) DebugSameOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(e.Module, e.Function, e.Arity), image));
    }

    internal static PreparedBeamImage Prepare171(ModuleRegistry registry, BeamDependencySelection dependencies, global::Erlang.Tests.PreparedBeamFixtureScope scope)
    {
        PreparedBeamImage image = scope.Prepare(() => registry.PrepareBeam(DebugSameOriginalAccess.Resource(DebugSameOriginalNames.FacetBeam), dependencies));
        DebugSameOriginalAccess.Require(image.Name == DebugSameOriginalNames.Debug && image.NativePrimitiveExports.Count == DebugSameOriginalNames.Signatures.Length);
        foreach (var s in DebugSameOriginalNames.Signatures) DebugSameOriginalAccess.Require(image.NativePrimitiveExports.Contains(new BeamFunctionSignature(s.Function, s.Arity)));

        return image;
    }
}
