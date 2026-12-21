namespace Erlang.Tests;

internal static class CodeServerRuntimeChecks
{
    internal static async Task Run()
    {
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using ProcessRuntime runtime = await Create();

        await CodeServerOriginalChecks.Run(runtime, cancellation.Token);
    }

    internal static Task<ProcessRuntime> Create() => Create(Array.Empty<string>());

    internal static Task<ProcessRuntime> Create(IEnumerable<string> fixtures)
        => Prepare(new ProcessRuntime(), fixtures);

    internal static async Task<ProcessRuntime> Prepare(ProcessRuntime runtime, IEnumerable<string> fixtures)
    {
        try
        {
            await runtime.InitializeModulesAsync(registry =>
            {
                RuntimeNativePrimitiveProviders.Register(runtime, registry,
                    RuntimeNativePrimitives.EtsStorageCore | RuntimeNativePrimitives.PersistentTermCore);
                RuntimeBootstrapFileSystem.Register(runtime, registry);
            });
            string[] declared = System.Text.Json.JsonSerializer.Deserialize<string[]>(
                LibraryDependencyOriginalHostChecks.ReadRetainedResource(LibraryDependencyOriginalNames.Dependencies))!;
            var dependencies = new BeamDependencySelection(declared.Concat(CodeServerRuntimeNames.Modules)
                .Concat(fixtures)
                .Concat([CodeServerOriginalNames.Erts, CodeServerOriginalNames.Subject, CodeServerOriginalNames.Observer,
                NativeProviderNames.Ets, NativeProviderNames.Module]));
            await PreparedBeamFixtureImages.PrepareAndPublishAsync(
                runtime,
                CodeServerRuntimeNames.Modules.Select(module => module == LibraryDependencyOriginalNames.FileModule
                    ? LibraryDependencyOriginalHostChecks.ReadRetainedResource(module + CodeServerOriginalNames.Beam)
                    : CodeServerOriginalFixture.Resource(module + CodeServerOriginalNames.Beam)),
                dependencies,
                (registry, images) =>
                {
                    if (registry.PublishPreparedBeam(images).Status != BeamPublicationStatus.Published)
                        throw new InvalidOperationException(CodeServerRuntimeNames.Failure);
                    foreach (PreparedBeamImage image in images)
                    {
                        var exports = registry.Exports.Where(export => export.Module == image.Name).ToArray();
                        if (exports.Length == 0 || exports.Any(export => !ReferenceEquals(
                            registry.SourceOwner(export.Module, export.Function, export.Arity),
                            image
                        )))
                            throw new InvalidOperationException(CodeServerRuntimeNames.Failure);
                    }
                }
            );
            await using (var actor = new RuntimeNodeFoundationHostActor(runtime))
                _ = await actor.InvokeAsync(async context => await runtime.Modules.Call(context,
                    CodeServerRuntimeNames.PrimFile, CodeServerRuntimeNames.OnLoad));

            return runtime;
        }
        catch
        {
            await runtime.DisposeAsync();

            throw;
        }
    }
}
