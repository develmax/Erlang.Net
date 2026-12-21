using Erlang;
namespace Erlang.Tests;

internal static class EtsCountersOriginalPreparation
{
    // Explicit generated source fragment, not unchanged whole official ets.beam.
    // Register real ETS11 before this explicit deletion2/query3/mutation5 composition.
    internal static PreparedBeamImage Prepare(ProcessRuntime runtime, ModuleRegistry registry)
    {
        RuntimeBootstrapEtsDeletion.Register(runtime, registry);
        RuntimeBootstrapEtsQueries414.Register(runtime, registry);
        RuntimeBootstrapEtsMutations414.Register(runtime, registry);
        RuntimeBootstrapEtsTraversal416.Register(runtime, registry);
        RuntimeBootstrapEtsCounter417.Register(runtime, registry);
        PreparedBeamImage facet = registry.PrepareBeam(
            EtsCountersOriginalAccess.Resource(EtsCountersOriginalNames.FacetBeam),
            new BeamDependencySelection([EtsCountersOriginalNames.Runtime, EtsCountersOriginalNames.Ets])
        );
        var actual = facet.NativePrimitiveExports.Select(signature => (signature.Name, signature.Arity)).ToHashSet();
        EtsCountersOriginalAccess.Require(facet.Name == EtsCountersOriginalNames.Ets
            && actual.Count == EtsCountersOriginalNames.CapturedNatives
            && actual.SetEquals(EtsCountersOriginalNames.NativeSignatures));

        return facet;
    }

    internal static void AssertPublished(ModuleRegistry registry, PreparedBeamImage facet)
    {
        var exports = registry.Exports.Where(export => export.Module == EtsCountersOriginalNames.Ets).ToArray();
        EtsCountersOriginalAccess.Require(exports.Length == EtsCountersOriginalNames.PublicExports);
        foreach (var export in exports)
            EtsCountersOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), facet));
    }

    internal static PreparedBeamImage Prepare171(ProcessRuntime runtime, ModuleRegistry registry, global::Erlang.Tests.PreparedBeamFixtureScope scope)
    {
        PreparedBeamImage facet = scope.Prepare(() => registry.PrepareBeam(
            EtsCountersOriginalAccess.Resource(EtsCountersOriginalNames.FacetBeam),
            new BeamDependencySelection([EtsCountersOriginalNames.Runtime, EtsCountersOriginalNames.Ets])
        ));
        var actual = facet.NativePrimitiveExports.Select(signature => (signature.Name, signature.Arity)).ToHashSet();
        EtsCountersOriginalAccess.Require(facet.Name == EtsCountersOriginalNames.Ets
            && actual.Count == EtsCountersOriginalNames.CapturedNatives
            && actual.SetEquals(EtsCountersOriginalNames.NativeSignatures));

        return facet;
    }

    internal static void Register171(ProcessRuntime runtime, ModuleRegistry registry)
    {
        RuntimeBootstrapEtsDeletion.Register(runtime, registry);
        RuntimeBootstrapEtsQueries414.Register(runtime, registry);
        RuntimeBootstrapEtsMutations414.Register(runtime, registry);
        RuntimeBootstrapEtsTraversal416.Register(runtime, registry);
        RuntimeBootstrapEtsCounter417.Register(runtime, registry);
    }
}
