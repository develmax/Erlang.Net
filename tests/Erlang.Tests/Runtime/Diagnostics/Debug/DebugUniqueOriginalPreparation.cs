namespace Erlang.Tests;

internal static class DebugUniqueOriginalPreparation
{
    internal static PreparedBeamImage Prepare(ModuleRegistry registry, BeamDependencySelection dependencies)
    {
        PreparedBeamImage image = registry.PrepareBeam(DebugUniqueOriginalAccess.Resource(DebugUniqueOriginalNames.FacetBeam), dependencies);
        DebugUniqueOriginalAccess.Require(image.Name == DebugUniqueOriginalNames.Debug && image.NativePrimitiveExports.Count == DebugUniqueOriginalNames.Signatures.Length);
        foreach (var s in DebugUniqueOriginalNames.Signatures) DebugUniqueOriginalAccess.Require(image.NativePrimitiveExports.Contains(new BeamFunctionSignature(s.Function, s.Arity)));

        return image;
    }

    internal static void AssertPublished(ModuleRegistry registry, PreparedBeamImage image)
    {
        var exports = registry.Exports.Where(e => e.Module == DebugUniqueOriginalNames.Debug).ToArray();
        DebugUniqueOriginalAccess.Require(exports.Length == 4);
        foreach (var e in exports) DebugUniqueOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(e.Module, e.Function, e.Arity), image));
    }

    internal static PreparedBeamImage Prepare171(ModuleRegistry registry, BeamDependencySelection dependencies, global::Erlang.Tests.PreparedBeamFixtureScope scope)
    {
        PreparedBeamImage image = scope.Prepare(() => registry.PrepareBeam(DebugUniqueOriginalAccess.Resource(DebugUniqueOriginalNames.FacetBeam), dependencies));
        DebugUniqueOriginalAccess.Require(image.Name == DebugUniqueOriginalNames.Debug && image.NativePrimitiveExports.Count == DebugUniqueOriginalNames.Signatures.Length);
        foreach (var s in DebugUniqueOriginalNames.Signatures) DebugUniqueOriginalAccess.Require(image.NativePrimitiveExports.Contains(new BeamFunctionSignature(s.Function, s.Arity)));

        return image;
    }
}
