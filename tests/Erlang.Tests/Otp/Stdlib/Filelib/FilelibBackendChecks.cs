using System.Security.Cryptography;
using static Erlang.Tests.FilelibContractNames;

namespace Erlang.Tests;

internal static class FilelibBackendChecks
{
    private static byte[] Read(string suffix, string expected)
    {
        var assembly = typeof(FilelibBackendChecks).Assembly;
        string name = assembly.GetManifestResourceNames().Single(resource => resource.EndsWith(suffix, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var output = new MemoryStream();
        stream.CopyTo(output);
        byte[] data = output.ToArray();
        FilelibContract.Require(Convert.ToHexString(SHA256.HashData(data)) == expected);

        return data;
    }

    internal static Task Managed() => FilelibContract.Replay(Read(Fixture, FixtureHash), null);

    internal static Task Original() => FilelibContract.Replay(Read(Fixture, FixtureHash), Read(Image, ImageHash));

    internal static Task ManagedPaths() => FilelibContract.Files(null);

    internal static Task OriginalPaths() => FilelibContract.Files(Read(Image, ImageHash));
}
