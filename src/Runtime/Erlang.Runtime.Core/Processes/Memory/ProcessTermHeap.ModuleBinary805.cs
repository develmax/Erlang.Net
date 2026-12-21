namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    internal bool CanOwnModuleImmutableOrdinary805(BitString source)
        => LiteralDomain800 is { IsSealed800: false }
            && source.ResourceBacking577.NativeStorage524 is null
            && source.ResourceBacking577.CanCaptureImmutableOrdinary
            && !source.ResourceBacking577.HasWritableOrigin
            && source.HasReferenceStorage425
            && source.BitLength > HeapBitStringLayout.MaximumBytes * HeapBitStringLayout.BitsPerByte;

    private ResourceBinaryDescriptor RequireImmutableModuleDescriptor805(ProcessTermSequence block)
    {
        if (!ReferenceEquals(block.Owner, this)) throw new InvalidOperationException(ProcessTermNames.ForeignRoot);
        if (!blocks.TryGetValue(block.Identity, out ProcessTermSequence? active) || !ReferenceEquals(active, block)
            || !resourceBits577.TryGetValue(block.Identity, out ResourceBinaryDescriptor? descriptor)
            || !ReferenceEquals(descriptor.Owner, this) || !ReferenceEquals(descriptor.Block, block))
            throw new ObjectDisposedException(nameof(ProcessTermSequence));
        if (block.Count != 0 || block.HeaderWords526 != ResourceBinaryNames.HeaderWords
            || block.RawPayloadWords556 != ResourceBinaryNames.DataWords
            || block.Slab.Cells.ReadHeader526(block.AllocationOffset526) != ResourceBinaryNames.Header)
            throw new InvalidOperationException(ModuleBinaryNames.Invalid);

        return descriptor;
    }

    private ResourceBitsRead ReadImmutableModuleBinary805(ProcessTermSequence block, ModuleLiteralDomain domain)
    {
        if (!ReferenceEquals(LiteralDomain800, domain) || !domain.IsSealed800)
            throw new InvalidOperationException(ModuleBinaryNames.Invalid);
        using ModuleLiteralRead read = domain.EnterRead800(block);
        ResourceBinaryDescriptor descriptor = RequireImmutableModuleDescriptor805(block);
        NativeOffheapHeader binRef = descriptor.BinRef;
        ProcessTermSequence reference = binRef.Block;
        using ModuleLiteralRead referenceRead = domain.EnterRead800(reference);
        OrdinaryBinaryBacking ordinary = binRef.OrdinaryBinary ?? throw new InvalidOperationException(ModuleBinaryNames.Invalid);
        if (!ReferenceEquals(binRef.Owner, this) || binRef.Kind != NativeOffheapKind.BinaryReference
            || !ReferenceEquals(ordinary.Runtime, runtime) || ordinary.IsWritable || ordinary.WritableBinding is not null
            || !ReferenceEquals(descriptor.Backing.NativeStorage524, ordinary)
            || !magicReferences576.TryGetValue(reference.Identity, out NativeOffheapHeader? registered)
            || !ReferenceEquals(registered, binRef) || !ReferenceEquals(reference.Owner, this)
            || !blocks.TryGetValue(reference.Identity, out ProcessTermSequence? live) || !ReferenceEquals(live, reference)
            || reference.Count != 0 || reference.HeaderWords526 != NativeOffheapNames.HeaderWords
            || reference.RawPayloadWords556 != NativeOffheapNames.DataWords
            || reference.Slab.Cells.ReadHeader526(reference.AllocationOffset526) != NativeOffheapNames.BinaryHeader)
            throw new InvalidOperationException(ModuleBinaryNames.Invalid);
        // This exact immutable reader admits both actual blocks. The existing
        // raw-cell checker still rejects Term/GCHandle cells; no generic heap
        // raw-address gate or process ownership rule is weakened.
        nint address = reference.Slab.Cells.RawAddress571(reference.AllocationOffset526, NativeOffheapNames.Words);
        nint binary = ordinary.BinaryPointer;
        nint next = (nint)reference.Slab.Cells.ReadNumeric556(reference.AllocationOffset526 + NativeOffheapNames.NextWord);
        if (address != binRef.Address || binary == 0 || ((nuint)binary & (nuint)(IntPtr.Size - 1)) != 0
            || reference.Slab.Cells.ReadNumeric556(reference.AllocationOffset526 + NativeOffheapNames.BinaryWord) != (nuint)binary
            || next == address || next != 0 && !magicAddresses576.ContainsKey(next))
            throw new InvalidOperationException(ModuleBinaryNames.Invalid);
        int offset = block.AllocationOffset526;
        nuint origin = block.Slab.Cells.ReadNumeric556(offset + ResourceBinaryNames.OriginWord);
        nuint data = block.Slab.Cells.ReadNumeric556(offset + ResourceBinaryNames.BaseWord);
        nuint start = block.Slab.Cells.ReadNumeric556(offset + ResourceBinaryNames.StartWord);
        nuint end = block.Slab.Cells.ReadNumeric556(offset + ResourceBinaryNames.EndWord);
        INativeBinaryStorage bytes = ordinary;
        if (origin != ((nuint)address | ResourceBinaryNames.BoxedTag)
            || (data & ResourceBinaryNames.FlagMask) != 0 || data != (nuint)bytes.Pointer524
            || end < start || end - start > int.MaxValue)
            throw new InvalidOperationException(ModuleBinaryNames.Invalid);
        Int128 bitOffset = (Int128)(UInt128)start;
        Int128 size = (Int128)(UInt128)(end - start);
        if (bitOffset < 0 || bitOffset > (Int128)bytes.DataLength524 * BitStringLayout.BitsPerByte - size)
            throw new InvalidOperationException(ModuleBinaryNames.Invalid);

        return new(checked((long)bitOffset), checked((int)size));
    }
}
