using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class StandardBootCollectorsPreparation
{
    internal static IReadOnlyList<PreparedBeamImage> Prepare(ModuleRegistry registry, BeamDependencySelection dependencies)
    {
        var hashes = JsonSerializer.Deserialize<Dictionary<string, string>>(
            ManagedCollectorsAccess.Resource(ManagedCollectorsNames.Manifest))!;
        StandardBootOriginalAccess.Require(hashes.Count == 2);
        var images = new List<PreparedBeamImage>();
        foreach (string module in new[] { ManagedCollectorsNames.Literal, ManagedCollectorsNames.Trace })
        {
            byte[] bytes = ManagedCollectorsAccess.Resource(module + StandardBootOriginalNames.Beam);
            StandardBootOriginalAccess.Require(hashes.TryGetValue(module + StandardBootOriginalNames.Beam, out string? hash)
                && hash == Convert.ToHexString(SHA256.HashData(bytes)));
            PreparedBeamImage image = registry.PrepareBeam(bytes, dependencies);
            StandardBootOriginalAccess.Require(image.Name == module && image.NativePrimitiveExports.Count == 2);
            images.Add(image);
        }

        return images;
    }

    internal static IReadOnlyList<PreparedBeamImage> Prepare171(ModuleRegistry registry, BeamDependencySelection dependencies, global::Erlang.Tests.PreparedBeamFixtureScope scope)
    {
        var hashes = JsonSerializer.Deserialize<Dictionary<string, string>>(
            ManagedCollectorsAccess.Resource(ManagedCollectorsNames.Manifest))!;
        StandardBootOriginalAccess.Require(hashes.Count == 2);
        var images = new List<PreparedBeamImage>();
        foreach (string module in new[] { ManagedCollectorsNames.Literal, ManagedCollectorsNames.Trace })
        {
            byte[] bytes = ManagedCollectorsAccess.Resource(module + StandardBootOriginalNames.Beam);
            StandardBootOriginalAccess.Require(hashes.TryGetValue(module + StandardBootOriginalNames.Beam, out string? hash)
                && hash == Convert.ToHexString(SHA256.HashData(bytes)));
            PreparedBeamImage image = scope.Prepare(() => registry.PrepareBeam(bytes, dependencies));
            StandardBootOriginalAccess.Require(image.Name == module && image.NativePrimitiveExports.Count == 2);
            images.Add(image);
        }

        return images;
    }
}
