using Erlang;

namespace Erlang.Tests;

internal static class BeamfileChunkOriginalPreparation
{
    // Only the pinned original native stub clause is selected into this facet.
    // No full original erts_internal71 completeness gate is relaxed.
    internal static PreparedBeamImage Prepare(ModuleRegistry registry, BeamDependencySelection dependencies)
    {
        PreparedBeamImage facet = registry.PrepareBeam(BeamfileChunkOriginalAccess.Resource(BeamfileChunkOriginalNames.FacetBeam), dependencies);
        BeamfileChunkOriginalAccess.Require(facet.Name == BeamfileChunkOriginalNames.Internal
            && facet.NativePrimitiveExports.Count == BeamfileChunkOriginalNames.CapturedNatives
            && facet.NativePrimitiveExports.Contains(new BeamFunctionSignature(BeamfileChunkOriginalNames.NativeFunction, 2)));

        return facet;
    }

    internal static void AssertPublished(ModuleRegistry registry, PreparedBeamImage facet)
    {
        var exports = registry.Exports.Where(export => export.Module == BeamfileChunkOriginalNames.Internal).ToArray();
        BeamfileChunkOriginalAccess.Require(exports.Length == BeamfileChunkOriginalNames.PublicExports
            && registry.HasExport(BeamfileChunkOriginalNames.Internal, BeamfileChunkOriginalNames.NativeFunction, 2)
            && registry.HasExport(BeamfileChunkOriginalNames.Internal, BeamfileChunkOriginalNames.ModuleInfo, 0)
            && registry.HasExport(BeamfileChunkOriginalNames.Internal, BeamfileChunkOriginalNames.ModuleInfo, 1));
        foreach (var export in exports)
            BeamfileChunkOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), facet));
    }

    internal static PreparedBeamImage Prepare171(ModuleRegistry registry, BeamDependencySelection dependencies, global::Erlang.Tests.PreparedBeamFixtureScope scope)
    {
        PreparedBeamImage facet = scope.Prepare(() => registry.PrepareBeam(BeamfileChunkOriginalAccess.Resource(BeamfileChunkOriginalNames.FacetBeam), dependencies));
        BeamfileChunkOriginalAccess.Require(facet.Name == BeamfileChunkOriginalNames.Internal
            && facet.NativePrimitiveExports.Count == BeamfileChunkOriginalNames.CapturedNatives
            && facet.NativePrimitiveExports.Contains(new BeamFunctionSignature(BeamfileChunkOriginalNames.NativeFunction, 2)));

        return facet;
    }
}
