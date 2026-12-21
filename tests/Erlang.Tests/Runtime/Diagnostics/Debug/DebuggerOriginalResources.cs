using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class DebuggerOriginalResources
{
    private static byte[] Raw(string name)
    {
        using Stream stream = typeof(DebuggerOriginalResources).Assembly.GetManifestResourceStream(
            DebuggerOriginalNames.ResourcePrefix + name) ?? throw new InvalidDataException(DebuggerOriginalNames.Failure);
        using var result = new MemoryStream();
        stream.CopyTo(result);

        return result.ToArray();
    }

    internal static byte[] Read(string name)
    {
        var manifest = JsonSerializer.Deserialize<Dictionary<string, string>>(Raw(DebuggerOriginalNames.Manifest))!;
        byte[] bytes = Raw(name);
        if (!manifest.TryGetValue(name, out string? expected) || Convert.ToHexString(SHA256.HashData(bytes)) != expected)
            throw new InvalidDataException(DebuggerOriginalNames.Failure);

        return bytes;
    }

    internal static async Task<ProcessRuntime> Start(LibraryDependencyOriginalSuite suite)
    {
        var runtime = new ProcessRuntime();
        try
        {
            await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
                runtime,
                async (registry, scope) =>
            {
                await runtime.InitializeModulesAsync(_ =>
                {
                    Erlang.Otp.OtpModules.Register(registry);
                });
                string[] modules = [DebuggerOriginalNames.Module, DebuggerOriginalNames.Observer, DebuggerOriginalNames.Subject];
                var dependencies = new BeamDependencySelection(modules.Concat([ErlangModuleNames.Module]));
                PreparedBeamImage[] images = modules.Select(name => scope.Prepare(() => registry.PrepareBeam(Read(name + ".beam"), dependencies))).ToArray();

                return _ =>
                {
                    if (images[0].NativePrimitiveExports.Count != DebuggerOriginalNames.NativeCount
                    || images.Skip(1).Any(image => image.NativePrimitiveExports.Count != 0)
                    || registry.PublishPreparedBeam(images).Status != BeamPublicationStatus.Published)
                        throw new InvalidOperationException(DebuggerOriginalNames.Failure);
                    foreach (var image in images)
                        if (registry.Exports.Where(export => export.Module == image.Name).Any(export =>
                        !ReferenceEquals(registry.SourceOwner(image.Name, export.Function, export.Arity), image)))
                            throw new InvalidOperationException(DebuggerOriginalNames.Failure);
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
