namespace Erlang;

internal sealed class RuntimeEtsHeirTransfer(
    RuntimeEtsFoundationTable table,
    RuntimeEtsOwnerTables group,
    RuntimeEtsHeir heir,
    RuntimeEtsReadLease? read
) : IDisposable
{
    internal RuntimeEtsFoundationTable Table { get; } = table;
    internal RuntimeEtsOwnerTables Group { get; } = group;
    internal RuntimeEtsHeir Heir { get; } = heir;
    internal RuntimeEtsReadLease? Read { get; } = read;

    public void Dispose() => Read?.Dispose();
}
