namespace Erlang;

// Created before C can change old private data. Closing does not revoke this
// particular operation; commit into a closed image retires rather than names it.
internal sealed class NativeResourceUpgradeCommit
{
    private readonly NativeResourceLoadTransaction transaction;
    private readonly NativeResourceTypeTable table;
    private readonly NativeResourcePublication publication;
    private int acquired544;

    private NativeResourceUpgradeCommit(
        NativeResourceLoadTransaction transaction,
        NativeResourceTypeTable table,
        NativeResourcePublication publication
    )
    {
        this.transaction = transaction;
        this.table = table;
        this.publication = publication;
    }

    internal static NativeResourceUpgradeCommit Create544(
        NativeResourceLoadTransaction transaction,
        NativeResourceTypeTable table,
        NativeResourcePublication publication
    ) => new(transaction, table, publication);

    // Only the admitted native transition calls this after callback success.
    // Callback writer ownership starts here, after normal schedulers resume.
    internal NativeResourcePublication AcquireAfterSuccess544()
    {
        if (Interlocked.CompareExchange(ref acquired544, 1, 0) != 0)
            throw new InvalidOperationException(NativeResourceUpgradeSnapshotNames.Repeated);
        transaction.EndLoading527();
        table.EnterPublication529();
        publication.Admit527();

        return publication;
    }
}
