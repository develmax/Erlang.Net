using System.Security.Cryptography;
using static Erlang.Tests.LocalFileContractNames;

namespace Erlang.Tests;

internal static class LocalFileBackendChecks
{
    private static byte[] Read(string suffix, string digest)
    {
        var assembly = typeof(LocalFileBackendChecks).Assembly;
        var resource = assembly.GetManifestResourceNames().Single(value => value.EndsWith(suffix, StringComparison.Ordinal));
        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var output = new MemoryStream();
        stream.CopyTo(output);
        var bytes = output.ToArray();
        LocalFileContract.Require(Convert.ToHexString(SHA256.HashData(bytes)) == digest);

        return bytes;
    }

    private static byte[] Image(string module) => Read(ImageRoot + module + ImageEnd, Images[module]);

    private static async Task Check(Func<string, byte[]>? image)
    {
        var fixture = Read(Fixture, FixtureHash);
        await LocalFileContract.RoundTrip(fixture, image);
        // Windows access bits, positioned I/O and errors are part of this oracle.
        if (OperatingSystem.IsWindows()) await LocalFileContract.Replay(fixture, image);
    }

    internal static Task Managed() => Check(null);

    internal static Task Original() => Check(Image);

    private static Task Owner(Func<string, byte[]>? image)
        => LocalFileContract.Lifetime(Read(LocalFileContract.LifetimeFile, LocalFileContract.LifetimeDigest), image);

    internal static void RegisterRelative(Action<string, Func<Task>> test)
    {
        const string managed = "otp/local-file-relative-managed";
        const string linked = "otp/local-file-relative-original";

        byte[] Input() => Read(LocalFileContract.RelativeFile, LocalFileContract.RelativeDigest);

        test(managed, () => LocalFileContract.Relative(Input(), null));
        test(linked, () => LocalFileContract.Relative(Input(), Image));
    }

    internal static Task ManagedOwner() => Owner(null);

    internal static Task OriginalOwner() => Owner(Image);
}
