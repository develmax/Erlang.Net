using System.Security.Cryptography;
using System.Text.Json;

namespace Erlang.Tests;

internal static class DebuggerDisabledAccess
{
    internal static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException(DebuggerDisabledTestNames.Failure);
    }

    private static byte[] Resource(string name)
    {
        using Stream stream = typeof(DebuggerDisabledAccess).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidDataException(DebuggerDisabledTestNames.Failure);
        using var memory = new MemoryStream();
        stream.CopyTo(memory);

        return memory.ToArray();
    }

    internal static byte[] Beam()
    {
        byte[] beam = Resource(DebuggerDisabledTestNames.Resource);
        var rows = JsonSerializer.Deserialize<Dictionary<string, string>>(Resource(DebuggerDisabledTestNames.Manifest))!;
        Require(rows.Count == 1 && rows.TryGetValue(DebuggerDisabledTestNames.Module + ".beam", out string? hash)
            && Convert.ToHexString(SHA256.HashData(beam)) == hash);

        return beam;
    }

    internal static ErlangFunction Capture(ProcessRuntime runtime)
    {
        Type type = typeof(ProcessRuntime).Assembly.GetType(DebuggerDisabledTestNames.NativeType, true)!;
        object?[] args = [runtime, DebuggerDisabledTestNames.Module, "supported", 0, null];
        Require((bool)type.GetMethod(DebuggerDisabledTestNames.Capture, DebuggerDisabledTestNames.Members)!.Invoke(null, args)!);

        return (ErlangFunction)args[4]!;
    }

    internal static void Cancel(ProcessContext context)
        => ((CancellationTokenSource)typeof(ProcessContext).GetProperty(DebuggerDisabledTestNames.Stop,
            DebuggerDisabledTestNames.Members)!.GetValue(context)!).Cancel();
}
