using Erlang;
namespace Erlang.Tests;

internal static class CollectorsOriginalPreparation
{
    internal static void Prepare(ModuleRegistry registry)
    {
        var declared = new BeamDependencySelection([CollectorsOriginalNames.Runtime,CollectorsOriginalNames.Internal,
            CollectorsOriginalNames.Literal,CollectorsOriginalNames.Trace]);
        var literal = registry.PrepareBeam(CollectorsOriginalAccess.Resource(CollectorsOriginalNames.LiteralBeam), declared);
        var trace = registry.PrepareBeam(CollectorsOriginalAccess.Resource(CollectorsOriginalNames.TraceBeam), declared);
        var worker = registry.PrepareBeam(CollectorsOriginalAccess.Resource(CollectorsOriginalNames.WorkerBeam), declared);
        CollectorsOriginalAccess.Require(literal.Name == CollectorsOriginalNames.Literal && trace.Name == CollectorsOriginalNames.Trace
            && worker.Name == CollectorsOriginalNames.Module && literal.NativePrimitiveExports.Count == 2
            && trace.NativePrimitiveExports.Count == 2 && worker.NativePrimitiveExports.Count == 0);
        CollectorsOriginalAccess.Require(registry.PublishPreparedBeam([literal, trace, worker]).Status == BeamPublicationStatus.Published);
        foreach (var image in new[] { literal, trace, worker })
            foreach (var export in registry.Exports.Where(e => e.Module == image.Name))
                CollectorsOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
        // This ordinary-entry witness does not spawn designated start/0 roles.
        // The unchanged compiled child/3 remains an ordinary runtime process.
    }

    internal static async Task Prepare171Async(ProcessRuntime runtime)
    {
        await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
            runtime,
            (registry, scope) =>
        {
            var declared = new BeamDependencySelection([CollectorsOriginalNames.Runtime,CollectorsOriginalNames.Internal,
                    CollectorsOriginalNames.Literal,CollectorsOriginalNames.Trace]);
            var literal = scope.Prepare(() => registry.PrepareBeam(CollectorsOriginalAccess.Resource(CollectorsOriginalNames.LiteralBeam), declared));
            var trace = scope.Prepare(() => registry.PrepareBeam(CollectorsOriginalAccess.Resource(CollectorsOriginalNames.TraceBeam), declared));
            var worker = scope.Prepare(() => registry.PrepareBeam(CollectorsOriginalAccess.Resource(CollectorsOriginalNames.WorkerBeam), declared));
            CollectorsOriginalAccess.Require(literal.Name == CollectorsOriginalNames.Literal && trace.Name == CollectorsOriginalNames.Trace
                && worker.Name == CollectorsOriginalNames.Module && literal.NativePrimitiveExports.Count == 2
                && trace.NativePrimitiveExports.Count == 2 && worker.NativePrimitiveExports.Count == 0);

            return ValueTask.FromResult<Action<ModuleRegistry>>(_ =>
            {
                CollectorsOriginalAccess.Require(registry.PublishPreparedBeam([literal, trace, worker]).Status == BeamPublicationStatus.Published);
                foreach (var image in new[] { literal, trace, worker })
                    foreach (var export in registry.Exports.Where(e => e.Module == image.Name))
                        CollectorsOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(export.Module, export.Function, export.Arity), image));
                // This ordinary-entry witness does not spawn designated start/0 roles.
                // The unchanged compiled child/3 remains an ordinary runtime process.

            });
        }
        );
    }
}
