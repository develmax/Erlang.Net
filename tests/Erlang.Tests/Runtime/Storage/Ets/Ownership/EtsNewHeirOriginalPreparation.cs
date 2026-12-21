using Erlang;
namespace Erlang.Tests;

internal static class EtsNewHeirOriginalPreparation
{
    // Explicit generated source fragment, not unchanged whole official ets.beam.
    // Explicit real native34 composition; whole official ETS51 gate remains unchanged.
    internal static PreparedBeamImage Prepare(ProcessRuntime runtime, ModuleRegistry registry)
    {
        RuntimeBootstrapEtsDeletion.Register(runtime, registry);
        RuntimeBootstrapEtsQueries414.Register(runtime, registry);
        RuntimeBootstrapEtsMutations414.Register(runtime, registry);
        RuntimeBootstrapEtsTraversal416.Register(runtime, registry);
        RuntimeBootstrapEtsCounter417.Register(runtime, registry);
        RuntimeBootstrapEtsRename418.Register(runtime, registry);
        RuntimeBootstrapEtsHeir419.Register(runtime, registry);
        PreparedBeamImage facet = registry.PrepareBeam(
            EtsNewHeirOriginalAccess.Resource(EtsNewHeirOriginalNames.FacetBeam),
            new BeamDependencySelection([EtsNewHeirOriginalNames.Runtime, EtsNewHeirOriginalNames.Ets])
        );
        var actual = facet.NativePrimitiveExports.Select(signature => (signature.Name, signature.Arity)).ToHashSet();
        EtsNewHeirOriginalAccess.Require(facet.Name == EtsNewHeirOriginalNames.Ets
            && actual.Count == EtsNewHeirOriginalNames.CapturedNatives
            && actual.SetEquals(EtsNewHeirOriginalNames.NativeSignatures));

        return facet;
    }

    internal static void AssertPublished(ModuleRegistry registry, PreparedBeamImage facet)
    {
        var exports = registry.Exports.Where(export => export.Module == EtsNewHeirOriginalNames.Ets).ToArray();
        EtsNewHeirOriginalAccess.Require(exports.Length == EtsNewHeirOriginalNames.PublicExports);
        foreach (var export in exports)
            EtsNewHeirOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), facet));
    }

    internal static PreparedBeamImage Prepare171(ProcessRuntime runtime, ModuleRegistry registry, global::Erlang.Tests.PreparedBeamFixtureScope scope)
    {
        PreparedBeamImage facet = scope.Prepare(() => registry.PrepareBeam(
            EtsNewHeirOriginalAccess.Resource(EtsNewHeirOriginalNames.FacetBeam),
            new BeamDependencySelection([EtsNewHeirOriginalNames.Runtime, EtsNewHeirOriginalNames.Ets])
        ));
        var actual = facet.NativePrimitiveExports.Select(signature => (signature.Name, signature.Arity)).ToHashSet();
        EtsNewHeirOriginalAccess.Require(facet.Name == EtsNewHeirOriginalNames.Ets
            && actual.Count == EtsNewHeirOriginalNames.CapturedNatives
            && actual.SetEquals(EtsNewHeirOriginalNames.NativeSignatures));

        return facet;
    }

    internal static void Register171(ProcessRuntime runtime, ModuleRegistry registry)
    {
        RuntimeBootstrapEtsDeletion.Register(runtime, registry);
        RuntimeBootstrapEtsQueries414.Register(runtime, registry);
        RuntimeBootstrapEtsMutations414.Register(runtime, registry);
        RuntimeBootstrapEtsTraversal416.Register(runtime, registry);
        RuntimeBootstrapEtsCounter417.Register(runtime, registry);
        RuntimeBootstrapEtsRename418.Register(runtime, registry);
        RuntimeBootstrapEtsHeir419.Register(runtime, registry);
    }
}
