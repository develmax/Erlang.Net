namespace Erlang;

internal sealed class NativeMapCopyNode(HamtViewNode source)
{
    internal HamtViewNode Source { get; } = source;
    internal int Row { get; set; } = -1;
    internal int Next { get; set; }
    internal List<NativeMapCopyNode> Children { get; } = new();
}
