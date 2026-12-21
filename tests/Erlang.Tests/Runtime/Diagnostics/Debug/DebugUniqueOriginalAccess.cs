using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class DebugUniqueOriginalAccess
{
    internal static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(DebugUniqueOriginalNames.Failure);
    }

    internal static byte[] Resource(string name)
    {
        byte[] Read(string file)
        {
            using var input = typeof(DebugUniqueOriginalAccess).Assembly.GetManifestResourceStream(DebugUniqueOriginalNames.Prefix + file)!;
            using var output = new MemoryStream();
            input.CopyTo(output);

            return output.ToArray();
        }
        var hashes = JsonSerializer.Deserialize<Dictionary<string, string>>(Read(DebugUniqueOriginalNames.Manifest))!;
        byte[] bytes = Read(name);
        Require(hashes.TryGetValue(name, out string? hash) && hash == Convert.ToHexString(SHA256.HashData(bytes)));

        return bytes;
    }
}
