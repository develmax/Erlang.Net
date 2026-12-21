using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class KernelBootOriginalAccess
{
    internal static byte[] Read(string name)
    {
        byte[] Raw(string file)
        {
            using var stream = typeof(KernelBootOriginalAccess).Assembly.GetManifestResourceStream(KernelBootOriginalNames.Prefix + file)
                ?? throw new InvalidOperationException(KernelBootOriginalNames.Failure);
            using var output = new MemoryStream();
            stream.CopyTo(output);

            return output.ToArray();
        }
        var manifest = JsonSerializer.Deserialize<Dictionary<string, string>>(Raw(KernelBootOriginalNames.Manifest))!;
        byte[] bytes = Raw(name);
        Require(manifest.TryGetValue(name, out string? hash) && Convert.ToHexString(SHA256.HashData(bytes)) == hash);

        return bytes;
    }

    internal static void Require(bool value)
    {
        if (!value)
            throw new InvalidOperationException(KernelBootOriginalNames.Failure);
    }
}
