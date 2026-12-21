using System.Security.Cryptography;
using System.Text.Json;
namespace Erlang.Tests;

internal static class DebugLocksAccess
{
    internal static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(DebugLocksNames.Failure);
    }

    internal static byte[] Beam()
    {
        byte[] Read(string name)
        {
            using var s = typeof(DebugLocksAccess).Assembly.GetManifestResourceStream(name)!;
            using var m = new MemoryStream();
            s.CopyTo(m);

            return m.ToArray();
        }
        byte[] beam = Read(DebugLocksNames.Resource);
        var hashes = JsonSerializer.Deserialize<Dictionary<string, string>>(Read(DebugLocksNames.Manifest))!;
        Require(hashes.Count == 1 && hashes[DebugLocksNames.Module + ".beam"] == Convert.ToHexString(SHA256.HashData(beam)));

        return beam;
    }

    internal static ErlangFunction Capture(ProcessRuntime runtime, string function, int arity)
    {
        var method = typeof(ProcessRuntime).Assembly.GetType(DebugLocksNames.NativeType, true)!.GetMethod(DebugLocksNames.Capture, DebugLocksNames.Members)!;
        object?[] args = [runtime, DebugLocksNames.Module, function, arity, null];
        Require((bool)method.Invoke(null, args)!);

        return (ErlangFunction)args[4]!;
    }

    internal static void Cancel(ProcessContext context) => ((CancellationTokenSource)typeof(ProcessContext).GetProperty(DebugLocksNames.Stop, DebugLocksNames.Members)!.GetValue(context)!).Cancel();
}
