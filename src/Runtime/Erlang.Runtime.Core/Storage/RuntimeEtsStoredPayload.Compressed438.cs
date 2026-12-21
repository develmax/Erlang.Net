namespace Erlang;

internal sealed partial class RuntimeEtsStoredPayload
{
    private RuntimeEtsStoredPayload(RuntimeEtsCompressed compressed)
    {
        compressed438 = compressed;
        ArrayPayloadBytes = compressed.ArrayPayloadBytes;
    }

    internal Term MaterializeKey438(long position, CancellationToken cancellation)
        => AtomicsHostAggregate.Publish(transaction => MaterializeKeySelected594(position, cancellation, transaction));

    internal Term MaterializeKeySelected594(
        long position,
        CancellationToken cancellation,
        AtomicsHostCopyTransaction transaction
    )
    {
        RuntimeEtsCompressed? compressed = Volatile.Read(ref compressed438);
        if (compressed is not null)
        {
            if (position != compressed.KeyPosition) throw new InvalidDataException(EtsCompressedNames.Invalid);

            return MaterializeNodesSelected594(
                compressed.KeyNodes,
                0,
                cancellation,
                transaction
            );
        }
        var owned = Volatile.Read(ref nodes) ?? throw new ObjectDisposedException(nameof(RuntimeEtsStoredPayload));
        if (owned[0].Kind != RuntimeEtsStoredKind.Tuple || owned[0].Children is not { } fields
            || position < 1 || position > fields.Length) throw new InvalidDataException(EtsCompressedNames.Invalid);

        return MaterializeNodesSelected594(
            owned,
            fields[(int)position - 1],
            cancellation,
            transaction
        );
    }
}
