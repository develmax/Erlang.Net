using Erlang;
using System.Security.Cryptography;
using System.Text.Json;
namespace Erlang.Tests;

internal static class InternalPortLoaderHostAccess
{
    internal static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(InternalPortLoaderHostNames.Failure);
    }

    internal static ErlangFunction Body(ProcessRuntime runtime, string function, int arity)
    {
        var type = typeof(ProcessRuntime).Assembly.GetType(InternalPortLoaderHostNames.NativeType, true)!;
        object?[] args = [runtime, InternalPortLoaderHostNames.Module, function, arity, null];
        Require((bool)type.GetMethod(InternalPortLoaderHostNames.Capture, InternalPortLoaderHostNames.Flags)!.Invoke(null, args)!);

        return (ErlangFunction)args[4]!;
    }

    internal static byte[] Resource(string name)
    {
        byte[] Read(string file)
        {
            using var input = typeof(InternalPortLoaderHostAccess).Assembly.GetManifestResourceStream(InternalPortLoaderHostNames.Prefix + file)!;
            using var output = new MemoryStream();
            input.CopyTo(output);

            return output.ToArray();
        }
        var hashes = JsonSerializer.Deserialize<Dictionary<string, string>>(Read(InternalPortLoaderHostNames.Manifest))!;
        byte[] bytes = Read(name);
        Require(hashes.TryGetValue(name, out string? expected) && expected == Convert.ToHexString(SHA256.HashData(bytes)));

        return bytes;
    }
}
