using System.Security.Cryptography;

namespace Erlang.Tests;

internal static class TupleContractChecks
{
    internal static Task Run() => BeamOrdsetsCoreHostChecks.RunSubject(
        TupleContractNames.Subject,
        Read,
        TupleContractNames.Values,
        TupleContractNames.Profiles,
        DebugSameHostAccess.Initialize
    );

    private static byte[] Read(string name)
    {
        if (!TupleContractNames.Digests.TryGetValue(name, out string? expected))
            return BeamOrdsetsCoreHostChecks.Read(name);

        using Stream input = typeof(TupleContractChecks).Assembly.GetManifestResourceStream(TupleContractNames.Prefix + name)
            ?? throw new InvalidDataException(TupleContractNames.Failure);
        using var output = new MemoryStream();
        input.CopyTo(output);
        byte[] bytes = output.ToArray();
        if (Convert.ToHexString(SHA256.HashData(bytes)) != expected)
            throw new InvalidDataException(TupleContractNames.Failure);

        return bytes;
    }
}
