namespace Erlang;

internal sealed class EtsCursorSnapshot(
    EtsCoreTableKind kind,
    Term handle,
    int slots,
    EtsCursorRow[] rows,
    int[] scanSlots
)
{
    internal EtsCoreTableKind Kind { get; } = kind;
    internal Term Handle { get; } = handle;
    internal int SlotExtent { get; } = slots;
    internal EtsCursorRow[] Rows { get; } = rows;
    internal int[] ScanSlots { get; } = scanSlots;
}
