namespace Erlang.Tests;

internal static class DebugLocksOriginalPreparation
{
    internal static PreparedBeamImage Prepare(ModuleRegistry registry, BeamDependencySelection dependencies)
    {
        PreparedBeamImage image = registry.PrepareBeam(DebugLocksOriginalAccess.Resource(DebugLocksOriginalNames.FacetBeam), dependencies);
        DebugLocksOriginalAccess.Require(image.Name == DebugLocksOriginalNames.Debug && image.NativePrimitiveExports.Count == DebugLocksOriginalNames.Signatures.Length);
        foreach (var s in DebugLocksOriginalNames.Signatures) DebugLocksOriginalAccess.Require(image.NativePrimitiveExports.Contains(new BeamFunctionSignature(s.Function, s.Arity)));

        return image;
    }

    internal static void AssertPublished(ModuleRegistry registry, PreparedBeamImage image)
    {
        var exports = registry.Exports.Where(e => e.Module == DebugLocksOriginalNames.Debug).ToArray();
        DebugLocksOriginalAccess.Require(exports.Length == 6);
        foreach (var e in exports) DebugLocksOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(e.Module, e.Function, e.Arity), image));
    }

    internal static PreparedBeamImage Prepare171(ModuleRegistry registry, BeamDependencySelection dependencies, global::Erlang.Tests.PreparedBeamFixtureScope scope)
    {
        PreparedBeamImage image = scope.Prepare(() => registry.PrepareBeam(DebugLocksOriginalAccess.Resource(DebugLocksOriginalNames.FacetBeam), dependencies));
        DebugLocksOriginalAccess.Require(image.Name == DebugLocksOriginalNames.Debug && image.NativePrimitiveExports.Count == DebugLocksOriginalNames.Signatures.Length);
        foreach (var s in DebugLocksOriginalNames.Signatures) DebugLocksOriginalAccess.Require(image.NativePrimitiveExports.Contains(new BeamFunctionSignature(s.Function, s.Arity)));

        return image;
    }
}
