using Erlang;
namespace Erlang.Tests;

internal static class EtsQueriesOriginalPreparation
{
    // Explicit generated source fragment, not unchanged whole official ets.beam.
    // Register existing ETS11 first. Separate opt-ins add two deletion and three query native kernels.
    internal static PreparedBeamImage Prepare(ProcessRuntime runtime, ModuleRegistry registry)
    {
        RuntimeBootstrapEtsDeletion.Register(runtime, registry);
        RuntimeBootstrapEtsQueries414.Register(runtime, registry);
        PreparedBeamImage facet = registry.PrepareBeam(
            EtsQueriesOriginalAccess.Resource(EtsQueriesOriginalNames.FacetBeam),
            new BeamDependencySelection([EtsQueriesOriginalNames.Runtime, EtsQueriesOriginalNames.Ets])
        );
        var actual = facet.NativePrimitiveExports.Select(signature => (signature.Name, signature.Arity)).ToHashSet();
        EtsQueriesOriginalAccess.Require(facet.Name == EtsQueriesOriginalNames.Ets
            && actual.Count == EtsQueriesOriginalNames.CapturedNatives
            && actual.SetEquals(EtsQueriesOriginalNames.NativeSignatures));

        return facet;
    }

    internal static void AssertPublished(ModuleRegistry registry, PreparedBeamImage facet)
    {
        var exports = registry.Exports.Where(export => export.Module == EtsQueriesOriginalNames.Ets).ToArray();
        EtsQueriesOriginalAccess.Require(exports.Length == EtsQueriesOriginalNames.PublicExports);
        foreach (var export in exports)
            EtsQueriesOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), facet));
    }

    internal static PreparedBeamImage Prepare171(ProcessRuntime runtime, ModuleRegistry registry, global::Erlang.Tests.PreparedBeamFixtureScope scope)
    {
        PreparedBeamImage facet = scope.Prepare(() => registry.PrepareBeam(
            EtsQueriesOriginalAccess.Resource(EtsQueriesOriginalNames.FacetBeam),
            new BeamDependencySelection([EtsQueriesOriginalNames.Runtime, EtsQueriesOriginalNames.Ets])
        ));
        var actual = facet.NativePrimitiveExports.Select(signature => (signature.Name, signature.Arity)).ToHashSet();
        EtsQueriesOriginalAccess.Require(facet.Name == EtsQueriesOriginalNames.Ets
            && actual.Count == EtsQueriesOriginalNames.CapturedNatives
            && actual.SetEquals(EtsQueriesOriginalNames.NativeSignatures));

        return facet;
    }

    internal static void Register171(ProcessRuntime runtime, ModuleRegistry registry)
    {
        RuntimeBootstrapEtsDeletion.Register(runtime, registry);
        RuntimeBootstrapEtsQueries414.Register(runtime, registry);
    }
}
