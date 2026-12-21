namespace Erlang;

internal sealed class HamtIndex
{
    internal HamtViewNode Root { get; }
    internal HamtHashLeases Ownership { get; }
    internal int Count { get; }
    internal object? RetainedOwnership { get; }

    internal HamtIndex(
        HamtViewNode root,
        HamtHashLeases ownership,
        int count,
        object? retainedOwnership = null
    )
    {
        Root = root;
        Ownership = ownership;
        Count = count;
        RetainedOwnership = retainedOwnership;
    }
}
