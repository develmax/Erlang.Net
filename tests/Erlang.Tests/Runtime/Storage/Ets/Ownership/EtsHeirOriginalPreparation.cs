using Erlang;
namespace Erlang.Tests;

internal static class EtsHeirOriginalPreparation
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
            EtsHeirOriginalAccess.Resource(EtsHeirOriginalNames.FacetBeam),
            new BeamDependencySelection([EtsHeirOriginalNames.Runtime, EtsHeirOriginalNames.Ets])
        );
        var actual = facet.NativePrimitiveExports.Select(signature => (signature.Name, signature.Arity)).ToHashSet();
        EtsHeirOriginalAccess.Require(facet.Name == EtsHeirOriginalNames.Ets
            && actual.Count == EtsHeirOriginalNames.CapturedNatives
            && actual.SetEquals(EtsHeirOriginalNames.NativeSignatures));

        return facet;
    }

    internal static void AssertPublished(ModuleRegistry registry, PreparedBeamImage facet)
    {
        var exports = registry.Exports.Where(export => export.Module == EtsHeirOriginalNames.Ets).ToArray();
        EtsHeirOriginalAccess.Require(exports.Length == EtsHeirOriginalNames.PublicExports);
        foreach (var export in exports)
            EtsHeirOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), facet));
    }

    internal static PreparedBeamImage Prepare171(ProcessRuntime runtime, ModuleRegistry registry, global::Erlang.Tests.PreparedBeamFixtureScope scope)
    {
        PreparedBeamImage facet = scope.Prepare(() => registry.PrepareBeam(
            EtsHeirOriginalAccess.Resource(EtsHeirOriginalNames.FacetBeam),
            new BeamDependencySelection([EtsHeirOriginalNames.Runtime, EtsHeirOriginalNames.Ets])
        ));
        var actual = facet.NativePrimitiveExports.Select(signature => (signature.Name, signature.Arity)).ToHashSet();
        EtsHeirOriginalAccess.Require(facet.Name == EtsHeirOriginalNames.Ets
            && actual.Count == EtsHeirOriginalNames.CapturedNatives
            && actual.SetEquals(EtsHeirOriginalNames.NativeSignatures));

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
