using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class InterpreterCodeResources
{
    internal static byte[] Read()
    {
        Dictionary<string, string> manifest = JsonSerializer.Deserialize<Dictionary<string, string>>(ReadResource(InterpreterCodeNames.ManifestResource))!;
        byte[] bytes = ReadResource(InterpreterCodeNames.Resource);
        if (manifest.Count != 1 || !manifest.TryGetValue(InterpreterCodeNames.Module + ".beam", out string? expected)
            || Convert.ToHexString(SHA256.HashData(bytes)) != expected)
            throw new InvalidDataException(InterpreterCodeNames.Failure);

        return bytes;
    }

    private static byte[] ReadResource(string name)
    {
        using Stream stream = typeof(InterpreterCodeResources).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidDataException(InterpreterCodeNames.Failure);
        using var result = new MemoryStream();
        stream.CopyTo(result);

        return result.ToArray();
    }
}
