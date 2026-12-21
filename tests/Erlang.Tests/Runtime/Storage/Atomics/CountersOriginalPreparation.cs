using Erlang;
namespace Erlang.Tests;

internal static class CountersOriginalPreparation
{
    // Exact selected pinned native clauses; full original 71-native gate remains intact.
    // Whole-module admission and physical cross-VM identity are not claimed.
    internal static PreparedBeamImage Prepare(ProcessRuntime runtime, ModuleRegistry registry)
    {
        PreparedBeamImage facet = registry.PrepareBeam(
            CountersOriginalAccess.Resource(CountersOriginalNames.FacetBeam),
            new BeamDependencySelection([CountersOriginalNames.Runtime, CountersOriginalNames.Internal])
        );
        var actual = facet.NativePrimitiveExports.Select(signature => (signature.Name, signature.Arity)).ToHashSet();
        CountersOriginalAccess.Require(facet.Name == CountersOriginalNames.Internal
            && actual.Count == CountersOriginalNames.CapturedNatives
            && actual.SetEquals(CountersOriginalNames.NativeSignatures));

        return facet;
    }

    internal static void AssertPublished(ModuleRegistry registry, PreparedBeamImage facet)
    {
        var exports = registry.Exports.Where(export => export.Module == CountersOriginalNames.Internal).ToArray();
        CountersOriginalAccess.Require(exports.Length == CountersOriginalNames.PublicExports);
        foreach (var export in exports)
            CountersOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), facet));
    }
}
