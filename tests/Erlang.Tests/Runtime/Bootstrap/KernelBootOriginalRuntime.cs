using System.Text.Json;
using Erlang;

namespace Erlang.Tests;

internal static class KernelBootOriginalRuntime
{
    internal static async Task<ProcessRuntime> Create(string admission, Func<ProcessRuntime, ModuleRegistry, PreparedBeamImage>? prepareEts = null)
    {
        ProcessRuntime runtime = await StandardBootOriginalRuntime.Create(
            admission,
            true,
            true,
            prepareEts: prepareEts
        );
        try
        {
            await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
                runtime,
                async (registry, scope) =>
            {
                await runtime.InitializeModulesAsync(_ =>
                {
                    {
                        RuntimeBootstrapInternalPorts416.Register(runtime, registry);
                    }
                    {
                        RuntimeBootstrapAtomics.Register(runtime, registry);
                    }
                    {
                        if (prepareEts is null)
                        {
                            RuntimeBootstrapEtsInspection420.Register(runtime, registry);
                        }
                    }
                });
                string[] modules = JsonSerializer.Deserialize<string[]>(StandardBootOriginalAccess.Resource(StandardBootOriginalNames.Dependencies))!;
                var dependencies = new BeamDependencySelection(modules.Append(KernelBootOriginalNames.Worker));
                var images = new List<PreparedBeamImage>
                            {
                                scope.Prepare(() => registry.PrepareBeam(RegexThreeOriginalAccess.Read(RegexThreeOriginalNames.Module + KernelBootOriginalNames.Beam), dependencies))
                            };
                foreach (string module in new[] { KernelBootOriginalNames.Internal, KernelBootOriginalNames.Purger })
                    images.Add(scope.Prepare(() => registry.PrepareBeam(KernelBootOriginalAccess.Read(module + KernelBootOriginalNames.Beam), dependencies)));

                return _ =>
                {
                    KernelBootOriginalAccess.Require(registry.PublishPreparedBeam(images.ToArray()).Status == BeamPublicationStatus.Published);
                    foreach (PreparedBeamImage image in images)
                        foreach (var export in registry.Exports.Where(item => item.Module == image.Name))
                            KernelBootOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(image.Name, export.Function, export.Arity), image));
                    // Idempotence must survive ownership moving to the exact original BEAM wrappers.
                    RuntimeBootstrapFileSystem.Register(runtime, registry);
                };
            }
            );

            return runtime;
        }
        catch
        {
            await runtime.DisposeAsync();
            throw;
        }
    }
}
