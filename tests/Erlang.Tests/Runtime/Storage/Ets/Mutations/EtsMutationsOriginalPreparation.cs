using Erlang;
namespace Erlang.Tests;

internal static class EtsMutationsOriginalPreparation
{
    // Explicit generated source fragment, not unchanged whole official ets.beam.
    // Register real ETS11 before this explicit deletion2/query3/mutation5 composition.
    internal static PreparedBeamImage Prepare(ProcessRuntime runtime, ModuleRegistry registry)
    {
        RuntimeBootstrapEtsDeletion.Register(runtime, registry);
        RuntimeBootstrapEtsQueries414.Register(runtime, registry);
        RuntimeBootstrapEtsMutations414.Register(runtime, registry);
        PreparedBeamImage facet = registry.PrepareBeam(
            EtsMutationsOriginalAccess.Resource(EtsMutationsOriginalNames.FacetBeam),
            new BeamDependencySelection([EtsMutationsOriginalNames.Runtime, EtsMutationsOriginalNames.Ets])
        );
        var actual = facet.NativePrimitiveExports.Select(signature => (signature.Name, signature.Arity)).ToHashSet();
        EtsMutationsOriginalAccess.Require(facet.Name == EtsMutationsOriginalNames.Ets
            && actual.Count == EtsMutationsOriginalNames.CapturedNatives
            && actual.SetEquals(EtsMutationsOriginalNames.NativeSignatures));

        return facet;
    }

    internal static void AssertPublished(ModuleRegistry registry, PreparedBeamImage facet)
    {
        var exports = registry.Exports.Where(export => export.Module == EtsMutationsOriginalNames.Ets).ToArray();
        EtsMutationsOriginalAccess.Require(exports.Length == EtsMutationsOriginalNames.PublicExports);
        foreach (var export in exports)
            EtsMutationsOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), facet));
    }

    internal static PreparedBeamImage Prepare171(ProcessRuntime runtime, ModuleRegistry registry, global::Erlang.Tests.PreparedBeamFixtureScope scope)
    {
        PreparedBeamImage facet = scope.Prepare(() => registry.PrepareBeam(
            EtsMutationsOriginalAccess.Resource(EtsMutationsOriginalNames.FacetBeam),
            new BeamDependencySelection([EtsMutationsOriginalNames.Runtime, EtsMutationsOriginalNames.Ets])
        ));
        var actual = facet.NativePrimitiveExports.Select(signature => (signature.Name, signature.Arity)).ToHashSet();
        EtsMutationsOriginalAccess.Require(facet.Name == EtsMutationsOriginalNames.Ets
            && actual.Count == EtsMutationsOriginalNames.CapturedNatives
            && actual.SetEquals(EtsMutationsOriginalNames.NativeSignatures));

        return facet;
    }

    internal static void Register171(ProcessRuntime runtime, ModuleRegistry registry)
    {
        RuntimeBootstrapEtsDeletion.Register(runtime, registry);
        RuntimeBootstrapEtsQueries414.Register(runtime, registry);
        RuntimeBootstrapEtsMutations414.Register(runtime, registry);
    }
}
