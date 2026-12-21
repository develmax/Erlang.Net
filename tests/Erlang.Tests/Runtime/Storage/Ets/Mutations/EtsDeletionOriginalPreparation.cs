using Erlang;
namespace Erlang.Tests;

internal static class EtsDeletionOriginalPreparation
{
    // Explicit generated source fragment, not unchanged whole official ets.beam.
    // Register existing ETS11 first. This separate opt-in adds only two real native kernels.
    internal static PreparedBeamImage Prepare(ProcessRuntime runtime, ModuleRegistry registry)
    {
        RuntimeBootstrapEtsDeletion.Register(runtime, registry);
        PreparedBeamImage facet = registry.PrepareBeam(
            EtsDeletionOriginalAccess.Resource(EtsDeletionOriginalNames.FacetBeam),
            new BeamDependencySelection([EtsDeletionOriginalNames.Runtime, EtsDeletionOriginalNames.Ets])
        );
        var actual = facet.NativePrimitiveExports.Select(signature => (signature.Name, signature.Arity)).ToHashSet();
        EtsDeletionOriginalAccess.Require(facet.Name == EtsDeletionOriginalNames.Ets
            && actual.Count == EtsDeletionOriginalNames.CapturedNatives
            && actual.SetEquals(EtsDeletionOriginalNames.NativeSignatures));

        return facet;
    }

    internal static void AssertPublished(ModuleRegistry registry, PreparedBeamImage facet)
    {
        var exports = registry.Exports.Where(export => export.Module == EtsDeletionOriginalNames.Ets).ToArray();
        EtsDeletionOriginalAccess.Require(exports.Length == EtsDeletionOriginalNames.PublicExports);
        foreach (var export in exports)
            EtsDeletionOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), facet));
    }

    internal static PreparedBeamImage Prepare171(ProcessRuntime runtime, ModuleRegistry registry, global::Erlang.Tests.PreparedBeamFixtureScope scope)
    {
        PreparedBeamImage facet = scope.Prepare(() => registry.PrepareBeam(
            EtsDeletionOriginalAccess.Resource(EtsDeletionOriginalNames.FacetBeam),
            new BeamDependencySelection([EtsDeletionOriginalNames.Runtime, EtsDeletionOriginalNames.Ets])
        ));
        var actual = facet.NativePrimitiveExports.Select(signature => (signature.Name, signature.Arity)).ToHashSet();
        EtsDeletionOriginalAccess.Require(facet.Name == EtsDeletionOriginalNames.Ets
            && actual.Count == EtsDeletionOriginalNames.CapturedNatives
            && actual.SetEquals(EtsDeletionOriginalNames.NativeSignatures));

        return facet;
    }

    internal static void Register171(ProcessRuntime runtime, ModuleRegistry registry)
    {
        RuntimeBootstrapEtsDeletion.Register(runtime, registry);
    }
}
