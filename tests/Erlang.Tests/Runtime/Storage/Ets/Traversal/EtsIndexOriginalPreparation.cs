using Erlang;
namespace Erlang.Tests;

internal static class EtsIndexOriginalPreparation
{
    // Explicit generated source fragment, not unchanged whole official ets.beam.
    // Explicit real native40 composition; whole official ETS51 gate remains unchanged.
    internal static PreparedBeamImage Prepare(ProcessRuntime runtime, ModuleRegistry registry)
    {
        RuntimeBootstrapEtsDeletion.Register(runtime, registry);
        RuntimeBootstrapEtsQueries414.Register(runtime, registry);
        RuntimeBootstrapEtsMutations414.Register(runtime, registry);
        RuntimeBootstrapEtsTraversal416.Register(runtime, registry);
        RuntimeBootstrapEtsCounter417.Register(runtime, registry);
        RuntimeBootstrapEtsRename418.Register(runtime, registry);
        RuntimeBootstrapEtsHeir419.Register(runtime, registry);
        RuntimeBootstrapEtsCompiled419.Register(runtime, registry);
        RuntimeBootstrapEtsAll420.Register(runtime, registry);
        RuntimeBootstrapEtsFixation420.Register(runtime, registry);
        PreparedBeamImage facet = registry.PrepareBeam(
            EtsIndexOriginalAccess.Resource(EtsIndexOriginalNames.FacetBeam),
            new BeamDependencySelection([EtsIndexOriginalNames.Runtime, EtsIndexOriginalNames.Ets])
        );
        var actual = facet.NativePrimitiveExports.Select(signature => (signature.Name, signature.Arity)).ToHashSet();
        EtsIndexOriginalAccess.Require(facet.Name == EtsIndexOriginalNames.Ets
            && actual.Count == EtsIndexOriginalNames.CapturedNatives
            && actual.SetEquals(EtsIndexOriginalNames.NativeSignatures));

        return facet;
    }

    internal static void AssertPublished(ModuleRegistry registry, PreparedBeamImage facet)
    {
        var exports = registry.Exports.Where(export => export.Module == EtsIndexOriginalNames.Ets).ToArray();
        EtsIndexOriginalAccess.Require(exports.Length == EtsIndexOriginalNames.PublicExports);
        foreach (var export in exports)
            EtsIndexOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), facet));
    }

    internal static PreparedBeamImage Prepare171(ProcessRuntime runtime, ModuleRegistry registry, global::Erlang.Tests.PreparedBeamFixtureScope scope)
    {
        PreparedBeamImage facet = scope.Prepare(() => registry.PrepareBeam(
            EtsIndexOriginalAccess.Resource(EtsIndexOriginalNames.FacetBeam),
            new BeamDependencySelection([EtsIndexOriginalNames.Runtime, EtsIndexOriginalNames.Ets])
        ));
        var actual = facet.NativePrimitiveExports.Select(signature => (signature.Name, signature.Arity)).ToHashSet();
        EtsIndexOriginalAccess.Require(facet.Name == EtsIndexOriginalNames.Ets
            && actual.Count == EtsIndexOriginalNames.CapturedNatives
            && actual.SetEquals(EtsIndexOriginalNames.NativeSignatures));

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
        RuntimeBootstrapEtsCompiled419.Register(runtime, registry);
        RuntimeBootstrapEtsAll420.Register(runtime, registry);
        RuntimeBootstrapEtsFixation420.Register(runtime, registry);
    }
}
