namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    internal ulong SharedBinaryWords()
    {
        lock (Gate)
        {
            ulong words = 0;
            foreach (var node in magicAddresses576.Values)
            {
                if (!node.Published) continue;
                // Magic references retain fixed allocations. Only ordinary
                // BinRefs can change capacity after publication. Keep the
                // process_info(binary) projection restricted to BinRefs.
                if (node.Kind == NativeOffheapKind.MagicReference)
                {
                    words += (ulong)node.PressureWords;
                    continue;
                }
                if (node.Kind != NativeOffheapKind.BinaryReference) continue;
                var row = node.OrdinaryBinary is { } ordinary
                    ? ordinary.ReadBinaryInfo822(node.Binary)
                    : node.Payload.ReadBinaryInfo822(node.Binary);
                words += row.OriginalSize / (ulong)IntPtr.Size;
            }

            return words;
        }
    }

    // Internal physical primitive, not process_info admission. Walk the actual
    // MSO chains, including registered provisional headers: a metadata flag
    // must not hide an incorrectly exposed physical ownership boundary.
    internal NativeBinaryInfoRow[] CaptureNativeBinaryInfo822()
        => CaptureOffHeapInfo(true, false).Binaries;

    internal (NativeBinaryInfoRow[] Binaries, NativeBinaryInfoRow[] Magic) CaptureOffHeapInfo(
        bool needBinaries, bool needMagic)
    {
        runtime.RequireBinaryInfoCapture822();
        lock (Gate)
        {
            ObjectDisposedException.ThrowIf(closing, this);
            var visited = new HashSet<nint>();
            var rows = new List<NativeBinaryInfoRow>();
            var magic = new List<NativeBinaryInfoRow>();
            foreach (nint head in new[] { magicOffHeap576, writableOffHeap })
            {
                nint cursor = head;
                while (cursor != 0)
                {
                    if (!visited.Add(cursor) || !magicAddresses576.TryGetValue(cursor, out var node))
                        throw new InvalidOperationException(NativeBinaryInfoNames.Invalid);
                    _ = RequireNativeOffheapHeader576(node.Block, node.Kind);
                    nint next = (nint)node.Block.Slab.Cells.ReadNumeric556(
                        node.Block.AllocationOffset526 + MagicReferenceNames.NextWord
                    );
                    if (needBinaries && node.Kind == NativeOffheapKind.BinaryReference)
                        rows.Add(node.OrdinaryBinary is { } ordinary
                            ? ordinary.ReadBinaryInfo822(node.Binary)
                            : node.Payload.ReadBinaryInfo822(node.Binary));
                    if (needMagic && node.Kind == NativeOffheapKind.MagicReference)
                        magic.Add(node.ReadMagicInfo());
                    cursor = next;
                }
            }
            if (visited.Count != magicReferences576.Count || visited.Count != magicAddresses576.Count)
                throw new InvalidOperationException(NativeBinaryInfoNames.Invalid);
            // OTP prepends a row for each BinRef, without backing deduplication.
            rows.Reverse();
            magic.Reverse();

            return (rows.ToArray(), magic.ToArray());
        }
    }
}
