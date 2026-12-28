using System.Security.Cryptography;
using static Erlang.Tests.FilenameContractNames;

namespace Erlang.Tests;

internal static class FilenameBackendChecks
{
    private static byte[] Read(string suffix, string digest)
    {
        var assembly = typeof(FilenameBackendChecks).Assembly;
        string name = assembly.GetManifestResourceNames().Single(resource => resource.EndsWith(suffix, StringComparison.Ordinal));
        using var input = assembly.GetManifestResourceStream(name)!;
        using var output = new MemoryStream();
        input.CopyTo(output);
        byte[] data = output.ToArray();
        FilenameContract.Require(Convert.ToHexString(SHA256.HashData(data)) == digest);

        return data;
    }

    internal static Task Managed()
        => FilenameContract.Replay(Read(Inputs, InputsDigest), null);

    internal static Task Original()
        => FilenameContract.Replay(Read(Inputs, InputsDigest), Read(Beam, BeamDigest));

    internal static async Task Missing()
    {
        await using var runtime = new ProcessRuntime();
        FilenameContract.Require(!runtime.Modules.Exports.Any(entry => entry.Module == Module));
        foreach (string name in Dependencies)
        {
            try
            {
                _ = RuntimeModuleSelection.Managed(Module, Dependencies.Where(module => module != name));
            }
            catch (ArgumentException)
            {
                continue;
            }
            throw new InvalidDataException(Failure);
        }
        try
        {
            _ = new RuntimeLibrarySelection([RuntimeModuleSelection.Managed(Module, Dependencies)]);
        }
        catch (ArgumentException)
        {
            return;
        }
        throw new InvalidDataException(Failure);
    }
}
