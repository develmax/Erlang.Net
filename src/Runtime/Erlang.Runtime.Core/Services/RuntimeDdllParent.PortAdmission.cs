namespace Erlang;

internal sealed partial class RuntimeDdllParent
{
    internal ValueTask<DdllParentRow> AcquirePort(ProcessContext owner, ErlDriverName name, ulong port)
        => Stable(owner, () => AcquirePortCore(name, port));

    internal ValueTask<bool> CanOpen(ProcessContext owner, ErlDriverName name)
        => Stable(owner, () => Find(name) is { State: not DdllParentStateKind.ForceReloading and not DdllParentStateKind.ForceUnloading });
}
