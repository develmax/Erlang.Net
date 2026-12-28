namespace Erlang;

public sealed partial class ProcessContext
{
    // MSO chains belong to the process heap. Pending fragments still own
    // their separate headers until import onto the heap.
    internal Term CaptureBinaryInfo823()
    {
        Runtime.RequireBinaryInfoCapture822();
        NativeBinaryInfoRow[] rows = termHeap506?.CaptureNativeBinaryInfo822() ?? [];

        return ProjectRows(rows);
    }

    internal ProcessInfoOwnerData CaptureOwnerData(IReadOnlyList<ProcessInfoItem> keys, bool self)
    {
        Runtime.RequireBinaryInfoCapture822();
        bool binary = keys.Any(key => key.Name == ProcessBinaryInfoNames.Binary);
        bool magic = keys.Any(key => key.Name == ProcessInfoResourceNames.MagicReference);
        Term backtrace = keys.Any(key => key.Name == ProcessDisplayNames.Backtrace)
            ? CaptureBacktrace(self) : Nil.Value;
        if (!(binary || magic) || termHeap506 is not { } heap)
            return new(Nil.Value, Nil.Value, backtrace);
        var rows = heap.CaptureOffHeapInfo(binary, magic);

        return new(ProjectRows(rows.Binaries), ProjectRows(rows.Magic), backtrace);
    }

    private static Term ProjectRows(NativeBinaryInfoRow[] rows)
        => Cons.From(rows.Select(row => Term.Tuple(
            new Integer(row.Identifier),
            new Integer(row.OriginalSize),
            Term.I(row.References)
        )));
}
