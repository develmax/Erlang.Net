namespace Erlang.Tests;

internal static class DebugInternalOriginalPreparation
{
    internal static PreparedBeamImage Prepare(ModuleRegistry registry, BeamDependencySelection dependencies)
    {
        PreparedBeamImage image = registry.PrepareBeam(DebugInternalOriginalAccess.Resource(DebugInternalOriginalNames.FacetBeam), dependencies);
        DebugInternalOriginalAccess.Require(image.Name == DebugInternalOriginalNames.Debug && image.NativePrimitiveExports.Count == DebugInternalOriginalNames.Signatures.Length);
        foreach (var s in DebugInternalOriginalNames.Signatures) DebugInternalOriginalAccess.Require(image.NativePrimitiveExports.Contains(new BeamFunctionSignature(s.Function, s.Arity)));

        return image;
    }

    internal static void AssertPublished(ModuleRegistry registry, PreparedBeamImage image)
    {
        var exports = registry.Exports.Where(e => e.Module == DebugInternalOriginalNames.Debug).ToArray();
        DebugInternalOriginalAccess.Require(exports.Length == 4);
        foreach (var e in exports) DebugInternalOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(e.Module, e.Function, e.Arity), image));
    }

    internal static PreparedBeamImage Prepare171(ModuleRegistry registry, BeamDependencySelection dependencies, global::Erlang.Tests.PreparedBeamFixtureScope scope)
    {
        PreparedBeamImage image = scope.Prepare(() => registry.PrepareBeam(DebugInternalOriginalAccess.Resource(DebugInternalOriginalNames.FacetBeam), dependencies));
        DebugInternalOriginalAccess.Require(image.Name == DebugInternalOriginalNames.Debug && image.NativePrimitiveExports.Count == DebugInternalOriginalNames.Signatures.Length);
        foreach (var s in DebugInternalOriginalNames.Signatures) DebugInternalOriginalAccess.Require(image.NativePrimitiveExports.Contains(new BeamFunctionSignature(s.Function, s.Arity)));

        return image;
    }
}
