namespace Erlang;

internal sealed class DdllParentRow
{
    internal DdllParentRow(
        ulong identity,
        ErlDriverName name,
        ErlDriverPath? path,
        bool linked,
        ulong ownerImage,
        bool killPorts
    )
    {
        Identity = identity;
        Name = name;
        Path = path;
        Linked = linked;
        OwnerImage = ownerImage;
        KillPorts = killPorts;
        Node = new(this);
    }

    internal ulong Identity { get; set; }
    internal ErlDriverName Name { get; }
    internal ErlDriverPath? Path { get; set; }
    internal bool Linked { get; }
    internal ulong OwnerImage { get; }
    internal bool KillPorts { get; set; }
    internal DdllParentStateKind State;
    internal LinkedListNode<DdllParentRow> Node { get; }
    internal LinkedList<DdllParentProcessReference> Processes { get; } = new();
    // Ports retains physical child custody; the subset is already dead to Erlang.
    internal HashSet<ulong> Ports { get; } = new();
    internal HashSet<ulong> ClosedPorts1311 { get; } = new();
    internal int ActivePortCount1311 => Ports.Count - ClosedPorts1311.Count;
    internal ErlDriverPath? ReloadPath;
    internal bool ReloadKillPorts;
    internal bool RetirementQueued;
    internal uint NativeFlags;
}
