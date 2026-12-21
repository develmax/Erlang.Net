namespace Erlang;

internal enum DdllParentStateKind
{
    Loading,
    Healthy,
    Unloading,
    ForceUnloading,
    Reloading,
    ForceReloading,
    Permanent
}
