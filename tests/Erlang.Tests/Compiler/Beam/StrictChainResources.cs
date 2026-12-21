using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class StrictChainResources
{
    internal static byte[] Image(string module)
    {
        Dictionary<string, string> manifest = JsonSerializer.Deserialize<Dictionary<string, string>>(Read(StrictChainNames.Manifest))!;
        string file = module + ".beam";
        byte[] bytes = Read(file);
        if (manifest.Count != 10 || !manifest.TryGetValue(file, out string? expected)
            || Convert.ToHexString(SHA256.HashData(bytes)) != expected)
            throw new InvalidDataException(StrictChainNames.Error);

        return bytes;
    }

    private static byte[] Read(string file)
    {
        using Stream stream = typeof(StrictChainResources).Assembly.GetManifestResourceStream(StrictChainNames.ResourcePrefix + file)
            ?? throw new InvalidDataException(StrictChainNames.Error);
        using var output = new MemoryStream();
        stream.CopyTo(output);

        return output.ToArray();
    }
}
