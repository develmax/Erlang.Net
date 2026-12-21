using System.Security.Cryptography;

namespace Erlang.Tests;

internal static class ContractReauditChecks
{
    internal static Task Run() => BeamOrdsetsCoreHostChecks.RunSubject(
        ContractReauditNames.Subject,
        Read,
        ContractReauditNames.Values,
        ContractReauditNames.Profiles
    );

    private static byte[] Read(string name)
    {
        if (!ContractReauditNames.Digests.TryGetValue(name, out string? expected))
            return BeamOrdsetsCoreHostChecks.Read(name);

        using Stream input = typeof(ContractReauditChecks).Assembly.GetManifestResourceStream(ContractReauditNames.Prefix + name)
            ?? throw new InvalidDataException(ContractReauditNames.Failure);
        using var output = new MemoryStream();
        input.CopyTo(output);

        byte[] bytes = output.ToArray();
        if (Convert.ToHexString(SHA256.HashData(bytes)) != expected)
            throw new InvalidDataException(ContractReauditNames.Failure);

        return bytes;
    }
}
