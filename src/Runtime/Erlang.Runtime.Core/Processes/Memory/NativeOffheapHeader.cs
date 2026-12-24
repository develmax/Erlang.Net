namespace Erlang;

// This record owns the real backing lease of ONE actual registered three-word
// wrapper. It is not an alternative identity or a counted shadow allocation.
internal sealed class NativeOffheapHeader
{
    private OrdinaryBinaryLease? ordinaryLease;
    internal OrdinaryBinaryBacking? OrdinaryBinary { get; }
    private NativeResourceRootLease? retained;
    private AtomicsBackingLease? atomicsRetained586;
    private CountersBackingLease? countersRetained596;
    internal CountersGuestRoot? Counters596 { get; }
    private BinaryProgramLease? binaryRetained598;
    private PreparedLoaderLease? preparedRetained807;
    internal PreparedLoaderOwner? Prepared807 { get; }
    internal BinaryProgramBacking? Binary598 { get; }
    private ReMagicLease? regexRetained597;
    internal ReMagicBacking? Regex597 { get; }
    private readonly NativeResourcePayload? payload;
    internal AtomicsGuestRoot? Atomics586 { get; }
    internal ProcessTermHeap Owner { get; }
    internal ProcessTermSequence Block { get; }
    internal NativeResourcePayload Payload => payload ?? throw new InvalidOperationException(MagicReferenceNames.Invalid);
    private readonly nint binarySnapshot;
    internal nint Binary => OrdinaryBinary?.BinaryPointer ?? binarySnapshot;
    internal nint Address { get; }
    internal NativeOffheapKind Kind { get; }
    internal ResourceReferenceTerm? MagicTerm { get; set; }
    internal bool Published { get; set; }
    internal long InitialPressureWords { get; }
    private PhysicalNodeLease? externalNode;
    internal PhysicalNodeLease? ExternalNode => externalNode;

    internal NativeOffheapHeader(
        ProcessTermHeap owner,
        ProcessTermSequence block,
        NativeResourcePayload payload,
        nint binary,
        nint address,
        NativeOffheapKind kind,
        NativeResourceRootLease lease
    )
    {
        Owner = owner;
        Block = block;
        this.payload = payload;
        InitialPressureWords = payload.ReferencedBytes527 / IntPtr.Size;
        binarySnapshot = binary;
        Address = address;
        Kind = kind;
        retained = lease;
    }

    internal NativeOffheapHeader(
        ProcessTermHeap owner,
        ProcessTermSequence block,
        AtomicsGuestRoot backing,
        nint binary,
        nint address,
        AtomicsBackingLease lease
    )
    {
        Owner = owner;
        Block = block;
        Atomics586 = backing;
        InitialPressureWords = checked((long)backing.Array.OriginalSize585) / IntPtr.Size;
        binarySnapshot = binary;
        Address = address;
        Kind = NativeOffheapKind.MagicReference;
        atomicsRetained586 = lease;
    }

    internal NativeOffheapHeader(
        ProcessTermHeap owner,
        ProcessTermSequence block,
        CountersGuestRoot backing,
        nint binary,
        nint address,
        CountersBackingLease lease
    )
    {
        Owner = owner;
        Block = block;
        Counters596 = backing;
        InitialPressureWords = checked((long)backing.Array.OriginalSize591) / IntPtr.Size;
        binarySnapshot = binary;
        Address = address;
        Kind = NativeOffheapKind.MagicReference;
        countersRetained596 = lease;
    }

    internal NativeOffheapHeader(
        ProcessTermHeap owner,
        ProcessTermSequence block,
        ReMagicBacking backing,
        nint binary,
        nint address,
        ReMagicLease lease
    )
    {
        Owner = owner;
        Block = block;
        Regex597 = backing;
        InitialPressureWords = (ReMagicNames.AllocationBytes - ReMagicNames.BinaryDataOffset) / IntPtr.Size;
        binarySnapshot = binary;
        Address = address;
        Kind = NativeOffheapKind.MagicReference;
        regexRetained597 = lease;
    }

    internal NativeOffheapHeader(
        ProcessTermHeap owner,
        ProcessTermSequence block,
        BinaryProgramBacking backing,
        nint binary,
        nint address,
        BinaryProgramLease lease
    )
    {
        Owner = owner;
        Block = block;
        Binary598 = backing;
        InitialPressureWords = backing.Arena598.HeapPressureWords;
        binarySnapshot = binary;
        Address = address;
        Kind = NativeOffheapKind.MagicReference;
        binaryRetained598 = lease;
    }

    internal NativeOffheapHeader(
        ProcessTermHeap owner,
        ProcessTermSequence block,
        OrdinaryBinaryBacking binary,
        nint address,
        OrdinaryBinaryLease lease
    )
    {
        Owner = owner;
        Block = block;
        OrdinaryBinary = binary;
        var state = binary.WritableState;
        InitialPressureWords = (state.Flags & NativeWritableBinaryLayout.Writable) != 0
            ? (long)state.Apparent / IntPtr.Size : state.Capacity / IntPtr.Size;
        binarySnapshot = binary.BinaryPointer;
        Address = address;
        Kind = NativeOffheapKind.BinaryReference;
        ordinaryLease = lease;
    }

    internal NativeOffheapHeader(
        ProcessTermHeap owner,
        ProcessTermSequence block,
        NativeOffheapKind kind,
        nint address,
        PhysicalNodeLease lease
    )
    {
        if (!ExternalIdentifierLayout.IsKind(kind)) throw new InvalidOperationException(ExternalIdentifierLayout.Invalid);
        Owner = owner;
        Block = block;
        Kind = kind;
        Address = address;
        binarySnapshot = lease.Address;
        externalNode = lease;
    }

    internal NativeOffheapHeader(
        ProcessTermHeap owner,
        ProcessTermSequence block,
        PreparedLoaderOwner backing,
        nint binary,
        nint address,
        PreparedLoaderLease lease
    )
    {
        Owner = owner;
        Block = block;
        Prepared807 = backing;
        InitialPressureWords = (backing.ActualAllocationBytes807 - NativeResourceMagic.BinaryBytesOffset527) / IntPtr.Size;
        binarySnapshot = binary;
        Address = address;
        Kind = NativeOffheapKind.MagicReference;
        preparedRetained807 = lease;
    }

    internal IReadOnlyList<uint> ReadNumbers586()
        => Prepared807 is { } prepared
            ? prepared.ReadNumbers807(preparedRetained807 ?? throw new ObjectDisposedException(nameof(NativeOffheapHeader)))
            : Binary598 is { } binary
            ? binary.Numbers598(binaryRetained598 ?? throw new ObjectDisposedException(nameof(NativeOffheapHeader)))
            : Regex597 is { } regex
            ? regex.Numbers597(regexRetained597 ?? throw new ObjectDisposedException(nameof(NativeOffheapHeader)))
            : Atomics586 is { } backing
            ? backing.MagicNumbers586(atomicsRetained586 ?? throw new ObjectDisposedException(nameof(NativeOffheapHeader)))
            : Counters596 is { } counters
                ? counters.MagicNumbers596(countersRetained596 ?? throw new ObjectDisposedException(nameof(NativeOffheapHeader)))
                : Payload.ReadMagicNumbers576(Binary);

    internal void Release576(bool guestGc)
    {
        try
        {
            NativeResourceRootLease? selected = Interlocked.Exchange(ref retained, null);
            if (guestGc)
                selected?.DisposeGuestGc536();
            else
                selected?.Dispose();
            Interlocked.Exchange(ref atomicsRetained586, null)?.Dispose();
            Interlocked.Exchange(ref countersRetained596, null)?.Dispose();
            try
            {
                Interlocked.Exchange(ref regexRetained597, null)?.Dispose();
            }
            finally
            {
                try
                {
                    Interlocked.Exchange(ref binaryRetained598, null)?.Dispose();
                }
                finally
                {
                    try
                    {
                        OrdinaryBinary?.DetachWritable(this);
                    }
                    finally
                    {
                        Interlocked.Exchange(ref ordinaryLease, null)?.Dispose();
                    }
                }
            }
        }
        finally
        {
            try
            {
                Interlocked.Exchange(ref preparedRetained807, null)?.Dispose();
            }
            finally
            {
                Interlocked.Exchange(ref externalNode, null)?.Dispose();
            }
        }
    }
}
