using System.Security.Cryptography;
using static Erlang.Tests.DigraphContractNames;
using static Erlang.Tests.DigraphContract;

namespace Erlang.Tests;

internal static class DigraphBackendChecks
{
    private static byte[] Read(string suffix, string digest)
    {
        var assembly = typeof(DigraphBackendChecks).Assembly;
        string name = assembly.GetManifestResourceNames().Single(resource => resource.EndsWith(suffix, StringComparison.Ordinal));
        using var input = assembly.GetManifestResourceStream(name)!;
        using var output = new MemoryStream();
        input.CopyTo(output);
        byte[] data = output.ToArray();
        Require(Convert.ToHexString(SHA256.HashData(data)) == digest);

        return data;
    }

    private static void Missing(string module, string[] dependencies)
    {
        foreach (var skipped in dependencies)
        {
            try
            {
                _ = RuntimeModuleSelection.Managed(module, dependencies.Where(name => name != skipped));
            }
            catch (ArgumentException)
            {
                continue;
            }
            throw new InvalidDataException(Failure);
        }
    }

    internal static async Task Refusals()
    {
        await using var runtime = new ProcessRuntime();
        Require(!runtime.Modules.Exports.Any(export => export.Module is Graph or Utilities));
        Missing(Graph, GraphDependencies);
        Missing(Utilities, UtilityDependencies);
        bool rejected = false;
        try
        {
            _ = new RuntimeLibrarySelection([RuntimeModuleSelection.Managed(Utilities, UtilityDependencies)]);
        }
        catch (ArgumentException)
        {
            rejected = true;
        }
        Require(rejected && !runtime.Modules.Exports.Any(export => export.Module is Graph or Utilities));
    }

    internal static Task Managed() => Replay(Read(Inputs, InputDigest), null, null);

    internal static Task Beam() => Replay(Read(Inputs, InputDigest), Read(GraphImage, GraphDigest), Read(UtilityImage, UtilityDigest));

    internal static async Task Mixed()
    {
        var fixture = Read(Inputs, InputDigest);
        await Replay(fixture, Read(GraphImage, GraphDigest), null);
        await Replay(fixture, null, Read(UtilityImage, UtilityDigest));
    }
}
