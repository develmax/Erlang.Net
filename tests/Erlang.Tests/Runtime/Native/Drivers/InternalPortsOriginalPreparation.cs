namespace Erlang.Tests;

internal static class InternalPortsOriginalPreparation
{
    internal static void Prepare(ProcessRuntime runtime, ModuleRegistry registry)
    {
        RuntimeBootstrapInternalPorts416.Register(runtime, registry);
        var selection = new BeamDependencySelection([InternalPortsOriginalNames.Runtime, InternalPortsOriginalNames.Internal]);
        PreparedBeamImage facet = registry.PrepareBeam(InternalPortsOriginalAccess.Resource(InternalPortsOriginalNames.FacetBeam), selection);
        PreparedBeamImage worker = registry.PrepareBeam(InternalPortsOriginalAccess.Resource(InternalPortsOriginalNames.WorkerBeam), selection);
        InternalPortsOriginalAccess.Require(facet.Name == InternalPortsOriginalNames.Internal
            && facet.NativePrimitiveExports.Count == InternalPortsOriginalNames.NativeCount
            && facet.NativePrimitiveExports.Select(signature => (signature.Name, signature.Arity)).ToHashSet()
                .SetEquals(InternalPortsOriginalNames.NativeSignatures)
            && worker.Name == InternalPortsOriginalNames.Module && worker.NativePrimitiveExports.Count == 0);
        InternalPortsOriginalAccess.Require(registry.PublishPreparedBeam([facet, worker]).Status == BeamPublicationStatus.Published);
        foreach (PreparedBeamImage image in new[] { facet, worker })
            foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                InternalPortsOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
    }

    internal static async Task Prepare171Async(ProcessRuntime runtime)
    {
        await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
            runtime,
            async (registry, scope) =>
        {
            await runtime.InitializeModulesAsync(_ =>
            {
                RuntimeBootstrapInternalPorts416.Register(runtime, registry);
            });
            var selection = new BeamDependencySelection([InternalPortsOriginalNames.Runtime, InternalPortsOriginalNames.Internal]);
            PreparedBeamImage facet = scope.Prepare(() => registry.PrepareBeam(InternalPortsOriginalAccess.Resource(InternalPortsOriginalNames.FacetBeam), selection));
            PreparedBeamImage worker = scope.Prepare(() => registry.PrepareBeam(InternalPortsOriginalAccess.Resource(InternalPortsOriginalNames.WorkerBeam), selection));
            InternalPortsOriginalAccess.Require(facet.Name == InternalPortsOriginalNames.Internal
                && facet.NativePrimitiveExports.Count == InternalPortsOriginalNames.NativeCount
                && facet.NativePrimitiveExports.Select(signature => (signature.Name, signature.Arity)).ToHashSet()
                    .SetEquals(InternalPortsOriginalNames.NativeSignatures)
                && worker.Name == InternalPortsOriginalNames.Module && worker.NativePrimitiveExports.Count == 0);

            return _ =>
            {
                InternalPortsOriginalAccess.Require(registry.PublishPreparedBeam([facet, worker]).Status == BeamPublicationStatus.Published);
                foreach (PreparedBeamImage image in new[] { facet, worker })
                    foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                        InternalPortsOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
            };
        }
        );
    }
}
