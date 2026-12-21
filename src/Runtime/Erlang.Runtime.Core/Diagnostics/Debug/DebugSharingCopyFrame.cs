namespace Erlang;

internal sealed class DebugSharingCopyFrame
{
    internal DebugSharingCopyFrame(Term source)
    {
        Source = source;
        Children = DebugSharingGraph.Children(source);
        Copied = new Term[Children.Length];
    }

    internal Term Source { get; }
    internal Term[] Children { get; }
    internal Term[] Copied { get; }
    internal int Index { get; set; }
}
