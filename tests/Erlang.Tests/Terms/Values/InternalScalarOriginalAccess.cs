using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class InternalScalarOriginalAccess
{
    internal static byte[] Read(string name)
    {
        byte[] Raw(string file)
        {
            using var stream = typeof(InternalScalarOriginalAccess).Assembly.GetManifestResourceStream(InternalScalarOriginalNames.ResourcePrefix + file)
                ?? throw new InvalidOperationException(InternalScalarOriginalNames.Failure);
            using var output = new MemoryStream();
            stream.CopyTo(output);

            return output.ToArray();
        }
        var manifest = JsonSerializer.Deserialize<Dictionary<string, string>>(Raw(InternalScalarOriginalNames.ResourceManifest))!;
        var bytes = Raw(name);
        if (!manifest.TryGetValue(name, out var expected) || Convert.ToHexString(SHA256.HashData(bytes)) != expected) throw new InvalidOperationException(InternalScalarOriginalNames.Failure);

        return bytes;
    }
}
