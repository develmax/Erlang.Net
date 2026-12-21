using System.Security.Cryptography;

namespace Erlang.Tests;

internal static class NumericContractChecks
{
    internal static async Task Run()
    {
        await BeamOrdsetsCoreHostChecks.RunSubject(
            NumericContractNames.Subject,
            Read,
            NumericContractNames.Values,
            NumericContractNames.Profiles,
            DebugSameHostAccess.Initialize
        );
        await InlineIntegerChecks.Run();
    }

    private static byte[] Read(string name)
    {
        if (!NumericContractNames.Digests.TryGetValue(name, out string? expected))
            return BeamOrdsetsCoreHostChecks.Read(name);

        using Stream input = typeof(NumericContractChecks).Assembly.GetManifestResourceStream(NumericContractNames.Prefix + name)
            ?? throw new InvalidDataException(NumericContractNames.Failure);
        using var output = new MemoryStream();
        input.CopyTo(output);
        byte[] bytes = output.ToArray();
        if (Convert.ToHexString(SHA256.HashData(bytes)) != expected)
            throw new InvalidDataException(NumericContractNames.Failure);

        return bytes;
    }
}
