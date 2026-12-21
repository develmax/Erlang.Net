namespace Erlang.NifNativeBackend;

internal sealed class NifPrintfCapture
{
    internal List<byte> Bytes { get; } = new();
    internal Exception? Failure { get; set; }
}
