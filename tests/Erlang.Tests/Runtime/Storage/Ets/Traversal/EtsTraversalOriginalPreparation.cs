using Erlang;
namespace Erlang.Tests;

internal static class EtsTraversalOriginalPreparation
{
    // Explicit generated source fragment, not unchanged whole official ets.beam.
    // Register real ETS11 before this explicit deletion2/query3/mutation5/traversal8 composition.
    internal static PreparedBeamImage Prepare(ProcessRuntime runtime, ModuleRegistry registry)
    {
        RuntimeBootstrapEtsDeletion.Register(runtime, registry);
        RuntimeBootstrapEtsQueries414.Register(runtime, registry);
        RuntimeBootstrapEtsMutations414.Register(runtime, registry);
        RuntimeBootstrapEtsTraversal416.Register(runtime, registry);
        PreparedBeamImage facet = registry.PrepareBeam(
            EtsTraversalOriginalAccess.Resource(EtsTraversalOriginalNames.FacetBeam),
            new BeamDependencySelection([EtsTraversalOriginalNames.Runtime, EtsTraversalOriginalNames.Ets])
        );
        var actual = facet.NativePrimitiveExports.Select(signature => (signature.Name, signature.Arity)).ToHashSet();
        EtsTraversalOriginalAccess.Require(facet.Name == EtsTraversalOriginalNames.Ets
            && actual.Count == EtsTraversalOriginalNames.CapturedNatives
            && actual.SetEquals(EtsTraversalOriginalNames.NativeSignatures));

        return facet;
    }

    internal static void AssertPublished(ModuleRegistry registry, PreparedBeamImage facet)
    {
        var exports = registry.Exports.Where(export => export.Module == EtsTraversalOriginalNames.Ets).ToArray();
        EtsTraversalOriginalAccess.Require(exports.Length == EtsTraversalOriginalNames.PublicExports);
        foreach (var export in exports)
            EtsTraversalOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), facet));
    }

    internal static PreparedBeamImage Prepare171(ProcessRuntime runtime, ModuleRegistry registry, global::Erlang.Tests.PreparedBeamFixtureScope scope)
    {
        PreparedBeamImage facet = scope.Prepare(() => registry.PrepareBeam(
            EtsTraversalOriginalAccess.Resource(EtsTraversalOriginalNames.FacetBeam),
            new BeamDependencySelection([EtsTraversalOriginalNames.Runtime, EtsTraversalOriginalNames.Ets])
        ));
        var actual = facet.NativePrimitiveExports.Select(signature => (signature.Name, signature.Arity)).ToHashSet();
        EtsTraversalOriginalAccess.Require(facet.Name == EtsTraversalOriginalNames.Ets
            && actual.Count == EtsTraversalOriginalNames.CapturedNatives
            && actual.SetEquals(EtsTraversalOriginalNames.NativeSignatures));

        return facet;
    }

    internal static void Register171(ProcessRuntime runtime, ModuleRegistry registry)
    {
        RuntimeBootstrapEtsDeletion.Register(runtime, registry);
        RuntimeBootstrapEtsQueries414.Register(runtime, registry);
        RuntimeBootstrapEtsMutations414.Register(runtime, registry);
        RuntimeBootstrapEtsTraversal416.Register(runtime, registry);
    }
}
