namespace Erlang.Tests;

internal static class DdllErrorOriginalPreparation
{
    internal static void Prepare(ProcessRuntime runtime, ModuleRegistry registry)
    {
        RuntimeBootstrapDdllError416.Register(runtime, registry);
        var selection = new BeamDependencySelection([DdllErrorOriginalNames.Runtime, DdllErrorOriginalNames.Internal]);
        PreparedBeamImage facet = registry.PrepareBeam(DdllErrorOriginalAccess.Resource(DdllErrorOriginalNames.FacetBeam), selection);
        PreparedBeamImage worker = registry.PrepareBeam(DdllErrorOriginalAccess.Resource(DdllErrorOriginalNames.WorkerBeam), selection);
        DdllErrorOriginalAccess.Require(facet.Name == DdllErrorOriginalNames.Internal
            && facet.NativePrimitiveExports.Count == DdllErrorOriginalNames.NativeCount
            && facet.NativePrimitiveExports.Select(signature => (signature.Name, signature.Arity)).ToHashSet()
                .SetEquals(DdllErrorOriginalNames.NativeSignatures)
            && worker.Name == DdllErrorOriginalNames.Module && worker.NativePrimitiveExports.Count == 0);
        DdllErrorOriginalAccess.Require(registry.PublishPreparedBeam([facet, worker]).Status == BeamPublicationStatus.Published);
        foreach (PreparedBeamImage image in new[] { facet, worker })
            foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                DdllErrorOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
    }

    internal static async Task Prepare171Async(ProcessRuntime runtime)
    {
        await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
            runtime,
            async (registry, scope) =>
        {
            await runtime.InitializeModulesAsync(_ =>
            {
                RuntimeBootstrapDdllError416.Register(runtime, registry);
            });
            var selection = new BeamDependencySelection([DdllErrorOriginalNames.Runtime, DdllErrorOriginalNames.Internal]);
            PreparedBeamImage facet = scope.Prepare(() => registry.PrepareBeam(DdllErrorOriginalAccess.Resource(DdllErrorOriginalNames.FacetBeam), selection));
            PreparedBeamImage worker = scope.Prepare(() => registry.PrepareBeam(DdllErrorOriginalAccess.Resource(DdllErrorOriginalNames.WorkerBeam), selection));
            DdllErrorOriginalAccess.Require(facet.Name == DdllErrorOriginalNames.Internal
                && facet.NativePrimitiveExports.Count == DdllErrorOriginalNames.NativeCount
                && facet.NativePrimitiveExports.Select(signature => (signature.Name, signature.Arity)).ToHashSet()
                    .SetEquals(DdllErrorOriginalNames.NativeSignatures)
                && worker.Name == DdllErrorOriginalNames.Module && worker.NativePrimitiveExports.Count == 0);

            return _ =>
            {
                DdllErrorOriginalAccess.Require(registry.PublishPreparedBeam([facet, worker]).Status == BeamPublicationStatus.Published);
                foreach (PreparedBeamImage image in new[] { facet, worker })
                    foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                        DdllErrorOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
            };
        }
        );
    }
}
