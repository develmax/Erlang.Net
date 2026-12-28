using System.Security.Cryptography;
using static Erlang.Tests.OsContractNames;

namespace Erlang.Tests;

internal static class OsBackendChecks
{
    private static byte[] Read(string suffix, string expected)
    {
        var assembly = typeof(OsBackendChecks).Assembly;
        string name = assembly.GetManifestResourceNames().Single(resource => resource.EndsWith(suffix, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var output = new MemoryStream();
        stream.CopyTo(output);
        byte[] data = output.ToArray();
        OsContract.Require(Convert.ToHexString(SHA256.HashData(data)) == expected);

        return data;
    }

    internal static Task Managed() => OsContract.Replay(Read(Fixture, FixtureHash), null);

    internal static Task Original() => OsContract.Replay(Read(Fixture, FixtureHash), Read(Image, ImageHash));

    internal static Task ManagedFiles() => OsContract.Files(null);

    internal static Task OriginalFiles() => OsContract.Files(Read(Image, ImageHash));
}
