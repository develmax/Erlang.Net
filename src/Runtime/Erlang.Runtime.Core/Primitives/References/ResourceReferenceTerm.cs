namespace Erlang;

public sealed class ResourceReferenceTerm : ReferenceTerm, IReferenceResourceSerialization
{
    internal ResourceReferenceTerm(ReferenceResourceEntry entry)
        : base(entry.Identity)
    {
        Entry = entry;
        AtomicsBacking586 = ReadAtomicsBacking586(entry);
        CountersBacking596 = ReadCountersBacking596(entry);
        RegexBacking597 = ReadRegexBacking597(entry);
        BinaryBacking598 = ReadBinaryBacking598(entry);
        PreparedBacking807 = ReadPreparedBacking807(entry);
    }

    internal ResourceReferenceTerm(ReferenceResourceEntry entry, ProcessTermSequence storage)
        : base(entry.Identity, storage)
    {
        Entry = entry;
        AtomicsBacking586 = ReadAtomicsBacking586(entry);
        RegexBacking597 = ReadRegexBacking597(entry);
        CountersBacking596 = ReadCountersBacking596(entry);
        BinaryBacking598 = ReadBinaryBacking598(entry);
        PreparedBacking807 = ReadPreparedBacking807(entry);
    }

    internal ResourceReferenceTerm(ReferenceResourceEntry entry, ReferenceTerm portableIdentity)
        : base(portableIdentity)
    {
        Entry = entry;
        AtomicsBacking586 = ReadAtomicsBacking586(entry);
        CountersBacking596 = ReadCountersBacking596(entry);
        RegexBacking597 = ReadRegexBacking597(entry);
        BinaryBacking598 = ReadBinaryBacking598(entry);
        PreparedBacking807 = ReadPreparedBacking807(entry);
    }

    internal ReferenceResourceEntry Entry { get; }
    internal AtomicsGuestRoot? AtomicsBacking586 { get; }
    internal AtomicsHostCustody? AtomicsHost586 { get; }
    internal ReMagicBacking? RegexBacking597 { get; }
    internal ReMagicHost? RegexHost597 { get; }

    internal ResourceReferenceTerm(ReferenceResourceEntry entry, ReferenceTerm identity, ReMagicHost host)
        : this(entry, identity)
    {
        RegexHost597 = host;
    }

    private static ReMagicBacking? ReadRegexBacking597(ReferenceResourceEntry entry)
        => entry.Kind == ReferenceResourceKind.Regex411 ? entry.Read<RePattern>().Backing597 : null;

    internal ResourceReferenceTerm(ReferenceResourceEntry entry, ReferenceTerm identity, AtomicsHostCustody host)
        : this(entry, identity)
    {
        AtomicsHost586 = host;
    }

    private static AtomicsGuestRoot? ReadAtomicsBacking586(ReferenceResourceEntry entry)
        => entry.Kind == ReferenceResourceKind.Atomics413 ? entry.Read<AtomicsGuestRoot>() : null;

    internal CountersGuestRoot? CountersBacking596 { get; }
    internal CountersHostCustody? CountersHost596 { get; }

    internal ResourceReferenceTerm(ReferenceResourceEntry entry, ReferenceTerm identity, CountersHostCustody host)
        : this(entry, identity)
    {
        CountersHost596 = host;
    }

    private static CountersGuestRoot? ReadCountersBacking596(ReferenceResourceEntry entry)
        => entry.Kind == ReferenceResourceKind.Counters421 ? entry.Read<CountersGuestRoot>() : null;

    internal BinaryProgramBacking? BinaryBacking598 { get; }
    internal BinaryProgramHost? BinaryHost598 { get; }

    internal ResourceReferenceTerm(ReferenceResourceEntry entry, ReferenceTerm identity, BinaryProgramHost host)
        : this(entry, identity)
    {
        BinaryHost598 = host;
    }

    private static BinaryProgramBacking? ReadBinaryBacking598(ReferenceResourceEntry entry)
        => entry.Kind == ReferenceResourceKind.BinarySearchPattern ? entry.Read<BinarySearchPattern>().Backing598 : null;

    internal PreparedLoaderOwner? PreparedBacking807 { get; }
    internal PreparedLoaderHost? PreparedHost807 { get; }

    internal ResourceReferenceTerm(ReferenceResourceEntry entry, ReferenceTerm identity, PreparedLoaderHost host)
        : this(entry, identity)
    {
        PreparedHost807 = host;
    }

    private static PreparedLoaderOwner? ReadPreparedBacking807(ReferenceResourceEntry entry)
        => entry.Kind == ReferenceResourceKind.PreparedBeam ? entry.Read<PreparedLoaderOwner>() : null;

    public ReferenceResourceKind ResourceKind => Entry.Kind;

    public void SaveReferenceIdentity() => Entry.Owner.Save(Entry);
}
