using System.Text.Json;
using Erlang;
namespace Erlang.Tests;

internal static class StandardBootOriginalRuntime
{
    internal static async Task<ProcessRuntime> Create(
        string admission,
        bool includeCollectors = false,
        bool includeWholePersistent = false,
        bool ownedProfile = false,
        Func<ProcessRuntime, ModuleRegistry, PreparedBeamImage>? prepareEts = null
    )
    {
        var runtime = OwnedGuestRuntimeFactory.Create(ownedProfile);
        try
        {
            _ = await RuntimeNativePrimitiveProviders.RegisterRegexAsync411(runtime, runtime.Modules, admission);
            await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
                runtime,
                async (registry, scope) =>
            {
                await runtime.InitializeModulesAsync(_ =>
                {
                    {
                        RuntimeNativePrimitiveProviders.Register(
                            runtime,
                            registry,
                            RuntimeNativePrimitives.EtsStorageCore | (includeWholePersistent ? RuntimeNativePrimitives.None : RuntimeNativePrimitives.PersistentTermCore)
                        );
                    }
                    {
                        RuntimeBootstrapFileSystem.Register(runtime, registry);
                    }
                    {
                        RuntimeBootstrapScheduler.Register(runtime, registry);
                    }
                    {
                        EtsDeletionOriginalPreparation.Register171(runtime, registry);
                    }
                });
                PreparedBeamImage deletionFacet = prepareEts is null
                    ? EtsDeletionOriginalPreparation.Prepare171(runtime, registry, scope)
                    : scope.Prepare(() => prepareEts(runtime, registry));
                StandardBootOriginalAccess.Require(deletionFacet.Name == EtsDeletionOriginalNames.Ets);
                string[] declared = JsonSerializer.Deserialize<string[]>(
                    StandardBootOriginalAccess.Resource(StandardBootOriginalNames.Dependencies))!;
                string[] modules = JsonSerializer.Deserialize<string[]>(
                    StandardBootOriginalAccess.Resource(StandardBootOriginalNames.Modules))!;
                var dependencies = new BeamDependencySelection(declared);
                PreparedBeamImage[] images = modules.Select(module => scope.Prepare(() => registry.PrepareBeam(
                    StandardBootOriginalAccess.Resource(module + StandardBootOriginalNames.Beam), dependencies
                ))).ToArray();
                images = prepareEts is null ? images.Append(deletionFacet).ToArray() : images.Prepend(deletionFacet).ToArray();
                if (includeWholePersistent)
                    images = images.Append(StandardBootPersistentPreparation.Prepare171(registry, dependencies, scope)).ToArray();
                if (includeCollectors)
                    images = images.Concat(StandardBootCollectorsPreparation.Prepare171(registry, dependencies, scope)).ToArray();

                return _ =>
                {
                    RuntimeBootstrapTty.Register(
                        runtime,
                        registry,
                        images.Single(image => image.Name == StandardBootOriginalNames.Tty),
                        RuntimeBootstrapTtyProfile.WindowsRedirectedNoTermcapAnsi
                    );
                    StandardBootOriginalAccess.Require(registry.PublishPreparedBeam(images).Status == BeamPublicationStatus.Published);
                    if (prepareEts is null)
                        EtsDeletionOriginalPreparation.AssertPublished(registry, deletionFacet);
                    foreach (PreparedBeamImage image in images)
                        foreach (var export in registry.Exports.Where(export => export.Module == image.Name))
                            StandardBootOriginalAccess.Require(ReferenceEquals(registry.SourceOwner(
                            image.Name, export.Function, export.Arity), image));
                };
            }
            );

            return runtime;
        }
        catch (Exception original)
        {
            try
            {
                await runtime.DisposeAsync();
            }
            catch (Exception cleanup)
            {
                throw new AggregateException(original, cleanup);
            }
            throw;
        }
    }
}
