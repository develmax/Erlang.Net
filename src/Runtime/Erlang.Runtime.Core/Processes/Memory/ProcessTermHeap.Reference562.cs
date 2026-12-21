namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    internal bool IsOrdinaryLocalReference562(Term value)
        => value.GetType() == typeof(ReferenceTerm)
            && value is ReferenceTerm { IsOrdinaryLocal562: true } reference
            && ReferenceEquals(reference.LocalIdentity, runtime.LocalIdentity);

    internal ReferenceTerm CreateReference562(ReferenceTerm source, ProcessTermConstruction construction)
    {
        if (!Monitor.IsEntered(Gate))
            throw new InvalidOperationException(CellStorageNames.GateRequired);
        if (!IsOrdinaryLocalReference562(source)
            || source.OwnedStorage562 is { } storage && !ReferenceEquals(storage.Owner, this))
            throw new InvalidOperationException(OrdinaryReferenceNames.Provenance);
        RequireReferencePlatform562();
        IReadOnlyList<uint> words = source.Words;
        if (words.Count != OrdinaryReferenceNames.NumberCount)
            throw new InvalidOperationException(CellStorageNames.InvalidHeader);
        ProcessTermSequence payload = AllocateEncoded526(
            [],
            [OrdinaryReferenceNames.Header],
            IntPtr.Size == sizeof(uint) ? NativeWordLayout.PackUints(words)
                : [((nuint)words[0] << OrdinaryReferenceNames.NumberBits) | OrdinaryReferenceNames.Marker,
                    words[1] | ((nuint)words[2] << OrdinaryReferenceNames.NumberBits)]
        );
        try
        {
            var result = new ReferenceTerm(source.LocalIdentity!, payload);
            construction.Publish(result);

            return result;
        }
        catch
        {
            ReleaseRegisteredHeader526(payload);
            throw;
        }
    }

    internal IReadOnlyList<uint> ReadReferenceWords562(ProcessTermSequence payload)
    {
        lock (Gate)
        {
            RequireReferencePlatform562();
            if (TryReadMagicWords576(payload, out var magicNumbers))
                return magicNumbers!;
            if (!ReferenceEquals(payload.Owner, this)
                || !blocks.TryGetValue(payload.Identity, out var active)
                || !ReferenceEquals(active, payload))
                throw new ObjectDisposedException(nameof(ProcessTermSequence));
            if (TryReadPidReferenceWords775(payload, out var pidNumbers))
                return pidNumbers!;
            if (payload.Count != 0 || payload.HeaderWords526 != OrdinaryReferenceNames.HeaderWords
                || payload.RawPayloadWords556 != OrdinaryReferenceNames.DataWords
                || payload.Slab.Cells.ReadHeader526(payload.AllocationOffset526) != OrdinaryReferenceNames.Header)
                throw new InvalidOperationException(CellStorageNames.InvalidHeader);
            int start = checked(payload.AllocationOffset526 + OrdinaryReferenceNames.HeaderWords);
            if (IntPtr.Size == sizeof(uint))
                return Array.AsReadOnly(new uint[]
                {
                    (uint)payload.Slab.Cells.ReadNumeric556(start),
                    (uint)payload.Slab.Cells.ReadNumeric556(start + 1),
                    (uint)payload.Slab.Cells.ReadNumeric556(start + 2)
                });
            nuint first = payload.Slab.Cells.ReadNumeric556(start);
            nuint second = payload.Slab.Cells.ReadNumeric556(checked(start + 1));
            if ((uint)first != OrdinaryReferenceNames.Marker)
                throw new InvalidOperationException(CellStorageNames.InvalidHeader);

            return Array.AsReadOnly(new uint[]
            {
                (uint)(first >> OrdinaryReferenceNames.NumberBits),
                (uint)second,
                (uint)(second >> OrdinaryReferenceNames.NumberBits)
            });
        }
    }

    private static void RequireReferencePlatform562()
    {
        if (!NativeWordLayout.Supported)
            throw new PlatformNotSupportedException(OrdinaryReferenceNames.Platform);
    }
}
