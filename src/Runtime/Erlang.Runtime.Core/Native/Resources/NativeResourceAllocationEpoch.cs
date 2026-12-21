namespace Erlang;

internal readonly struct NativeResourceAllocationEpoch : IDisposable
{
    private readonly NativeResourceTypeTable? table;

    internal NativeResourceAllocationEpoch(NativeResourceTypeTable? table)
    {
        this.table = table;
        table?.EnterRead527();
    }

    public void Dispose() => table?.LeaveRead527();
}
