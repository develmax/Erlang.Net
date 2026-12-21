using Erlang;
namespace Erlang.Tests;

internal static class InternalOwnerOriginalPreparation
{
    // Exact selected pinned native clauses; full original 71-native gate remains intact.
    // Whole-module admission and physical cross-VM identity are not claimed.
    internal static PreparedBeamImage Prepare(ProcessRuntime runtime, ModuleRegistry registry)
    {
        PreparedBeamImage facet = registry.PrepareBeam(
            InternalOwnerOriginalAccess.Resource(InternalOwnerOriginalNames.FacetBeam),
            new BeamDependencySelection([InternalOwnerOriginalNames.Runtime, InternalOwnerOriginalNames.Internal])
        );
        var actual = facet.NativePrimitiveExports.Select(signature => (signature.Name, signature.Arity)).ToHashSet();
        InternalOwnerOriginalAccess.Require(facet.Name == InternalOwnerOriginalNames.Internal
            && actual.Count == InternalOwnerOriginalNames.CapturedNatives
            && actual.SetEquals(InternalOwnerOriginalNames.NativeSignatures));

        return facet;
    }

    internal static void AssertPublished(ModuleRegistry registry, PreparedBeamImage facet)
    {
        var exports = registry.Exports.Where(export => export.Module == InternalOwnerOriginalNames.Internal).ToArray();
        InternalOwnerOriginalAccess.Require(exports.Length == InternalOwnerOriginalNames.PublicExports);
        foreach (var export in exports)
            InternalOwnerOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), facet));
    }

    internal static PreparedBeamImage Prepare171(ProcessRuntime runtime, ModuleRegistry registry, global::Erlang.Tests.PreparedBeamFixtureScope scope)
    {
        PreparedBeamImage facet = scope.Prepare(() => registry.PrepareBeam(
            InternalOwnerOriginalAccess.Resource(InternalOwnerOriginalNames.FacetBeam),
            new BeamDependencySelection([InternalOwnerOriginalNames.Runtime, InternalOwnerOriginalNames.Internal])
        ));
        var actual = facet.NativePrimitiveExports.Select(signature => (signature.Name, signature.Arity)).ToHashSet();
        InternalOwnerOriginalAccess.Require(facet.Name == InternalOwnerOriginalNames.Internal
            && actual.Count == InternalOwnerOriginalNames.CapturedNatives
            && actual.SetEquals(InternalOwnerOriginalNames.NativeSignatures));

        return facet;
    }
}
