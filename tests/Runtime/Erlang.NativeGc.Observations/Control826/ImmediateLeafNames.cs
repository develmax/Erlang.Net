namespace Erlang.Tests;

internal static class ImmediateLeafNames
{
    internal const string Mode = "immediateDiscovery";
    internal const string DetachedCopy = "Erlang.OwnedTermDetachedCopy";
    internal const string DetachedMethod = "Copy";
    internal const string Escape = "Erlang.MailboxValueEscape";
    internal const string CanMaterializeMethod = "CanMaterialize";
    internal const string RequiresDetachMethod = "RequiresDetach";
    internal const string ResourceTraversal = "Erlang.ResourceRootTraversal";
    internal const string Enqueue = "EnqueueChildren";
    internal const string PopMethod = "TryPop";
    internal const string Known = "KnownNodes";
    internal const string ObserveMethod = "Observe";
    internal const string NodeSnapshot = "Snapshot";
    internal const string Atoms = "AtomNames";
    internal const string Exists = "Exists";
    internal const string Node = "portable_leaf@localhost";
    internal const string Marker = "portable_leaf_atom";
    internal const string Failure = "Portable list traversal changed another root or retained immediate leaves.";
    internal const string Measurement = "immediate discovery walk={0} shared={1} distinct={2}";
    internal const int Count = 256;
    internal const int Repeats = 8;
    internal const int LargeShift = 128;
    internal const int ByteBits = 8;
    internal const int TagBits = 5;
}
