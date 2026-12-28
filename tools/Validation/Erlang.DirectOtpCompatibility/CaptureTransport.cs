using System.Security.Cryptography;
using Erlang;
using static DirectCheckNames;

internal static class CaptureTransport
{
    private const string Option = "--vm-capture";
    private const string Unsupported = "Expected a compiler or type capture for replay in the target VM";
    internal const int Rejected = 2;
    internal const string Changed = "Transported ETF terms differ from the original capture";

    internal static byte[]? Extract(ref string[] args)
    {
        if (args is not [Option, ..])
            return null;
        if (args is not ([_, _, CompilerCheckNames.Ambient or TypeCheckNames.Ambient, _, Managed or Isolated]
            or [_, _, CompilerCheckNames.Ambient or TypeCheckNames.Ambient, _, Original, _]))
            throw new InvalidDataException(Unsupported);
        byte[] bytes = File.ReadAllBytes(args[1]);
        args = args[2..];

        return bytes;
    }

    // Read the complete stream once in the receiving VM. The host-side
    // canonical copy supplies an equality control, never atom ordinals.
    internal static LinkedCheckModule[]? Decode(
        ProcessRuntime runtime,
        string profile,
        byte[] bytes,
        Term original
    )
    {
        using var scope = runtime.EnterAtomScope();
        Term received = profile switch
        {
            CompilerCheckNames.Run => CompilerCapture.Read(bytes),
            TypeCheckNames.Run => TypeCaptureAdmission.Decode(bytes),
            _ => throw new InvalidDataException(Unsupported)
        };
        if (!received.Equals(original))
            return null;

        return Cons.Items(received).Cast<TupleTerm>().Select(row => new LinkedCheckModule(row, profile)).ToArray();
    }

    internal static object Report(byte[] bytes, object observations) => new
    {
        receivedBytes = bytes.Length,
        receivedSha256 = Convert.ToHexString(SHA256.HashData(bytes)),
        observations
    };
}
