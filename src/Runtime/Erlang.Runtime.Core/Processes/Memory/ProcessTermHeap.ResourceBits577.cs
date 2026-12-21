namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    private readonly Dictionary<long, ResourceBinaryDescriptor> resourceBits577 = new();

    internal bool IsNativeResourceBinary577(Term value)
        => value is BitString bits
            && bits.ResourceBacking577.NativeStorage524?.ResourceIdentity524 is NativeResourcePayload;

    internal BitString CreateResourceBits577(BitString source, ProcessTermConstruction construction, bool preserveSliceOrigin = true)
    {
        if (!Monitor.IsEntered(Gate))
            throw new InvalidOperationException(CellStorageNames.GateRequired);
        if (closing || !frames.Contains(construction.Frame517) || construction.Frame517.IsDisposed
            || !construction.Contains(source))
            throw new InvalidOperationException(ResourceBinaryNames.Custody);
        if (Storage(source) is { } existing && !ReferenceEquals(existing.Owner, this))
            throw new InvalidOperationException(ProcessTermNames.ForeignRoot);
        BinaryBacking backing = source.ResourceBacking577;
        INativeBinaryStorage native = backing.NativeStorage524
            ?? throw new InvalidOperationException(ResourceBinaryNames.Invalid);
        NativeResourcePayload payload = native.ResourceIdentity524 as NativeResourcePayload
            ?? throw new InvalidOperationException(ResourceBinaryNames.Invalid);
        if (!ReferenceEquals(payload.Runtime, runtime))
            throw new NotSupportedException(NativeResourceLifetimeNames.Foreign);
        ResourceBitsRead read = source.CaptureResourceBits577();
        nint data = native.Pointer524;
        int bytes = native.DataLength524;
        if (read.BitOffset < 0 || read.BitLength < 0 || read.BitOffset > checked((long)bytes * BitStringLayout.BitsPerByte) - read.BitLength)
            throw new InvalidOperationException(ResourceBinaryNames.Invalid);
        NativeOffheapHeader? binRef = null;
        bool createdBinRef = false;
        if (preserveSliceOrigin && source.ResourceSliceOrigin577 is { } origin)
        {
            if (!construction.Contains(origin) || !TryGetResourceBitsDescriptor577(origin, out var original)
                || !ReferenceEquals(original!.Backing, backing))
                throw new InvalidOperationException(ResourceBinaryNames.Custody);
            binRef = original.BinRef;
        }
        construction.PrepareResourceBitsTracking577();
        resourceBits577.EnsureCapacity(checked(resourceBits577.Count + 1));
        ProcessTermSequence? block = null;
        ResourceBinaryDescriptor? descriptor = null;
        try
        {
            if (binRef is null)
            {
                binRef = AllocateNativeOffheapHeader576(
                    source,
                    payload,
                    NativeOffheapKind.BinaryReference,
                    construction
                );
                createdBinRef = true;
            }
            _ = RequireNativeOffheapHeader576(binRef.Block, NativeOffheapKind.BinaryReference);
            nuint rawData = (nuint)data;
            nuint adjustment = rawData & ResourceBinaryNames.FlagMask;
            nuint start = checked((nuint)read.BitOffset + adjustment * BitStringLayout.BitsPerByte);
            nuint end = checked(start + (nuint)read.BitLength);
            nuint originWord = (nuint)ReadNativeOffheapAddress576(binRef.Block, NativeOffheapKind.BinaryReference)
                | ResourceBinaryNames.BoxedTag;
            block = AllocateEncoded526([], [ResourceBinaryNames.Header], [rawData - adjustment, start, end, originWord]);
            descriptor = new(
                this,
                block,
                binRef,
                backing,
                data,
                bytes
            );
            resourceBits577.Add(block.Identity, descriptor);
            construction.TrackResourceBits577(descriptor);
            var result = new BitString(backing, block);
            construction.Publish(result);

            return result;
        }
        catch
        {
            if (block is not null)
            {
                resourceBits577.Remove(block.Identity);
                if (blocks.TryGetValue(block.Identity, out var active) && ReferenceEquals(active, block))
                    ReleaseRegisteredHeader526(block);
            }
            if (createdBinRef && binRef is not null)
                RollbackNativeOffheapHeader576(binRef);
            throw;
        }
    }

    internal ResourceBitsRead ReadResourceBits577(ProcessTermSequence block)
    {
        if (LiteralDomain800 is { IsSealed800: true } domain) return ReadImmutableModuleBinary805(block, domain);
        lock (Gate)
        {
            ResourceBinaryDescriptor descriptor = RequireResourceBitsDescriptor577(block);
            NativeOffheapHeader binRef = RequireNativeOffheapHeader576(descriptor.BinRef.Block, NativeOffheapKind.BinaryReference);
            int offset = block.AllocationOffset526;
            nuint origin = block.Slab.Cells.ReadNumeric556(offset + ResourceBinaryNames.OriginWord);
            if (origin != ((nuint)ReadNativeOffheapAddress576(binRef.Block, NativeOffheapKind.BinaryReference) | ResourceBinaryNames.BoxedTag))
                throw new InvalidOperationException(ResourceBinaryNames.Invalid);
            nuint baseFlags = block.Slab.Cells.ReadNumeric556(offset + ResourceBinaryNames.BaseWord);
            nuint start = block.Slab.Cells.ReadNumeric556(offset + ResourceBinaryNames.StartWord);
            nuint end = block.Slab.Cells.ReadNumeric556(offset + ResourceBinaryNames.EndWord);
            nuint flags = baseFlags & ResourceBinaryNames.FlagMask;
            if (end < start || end - start > int.MaxValue || flags == NativeWritableBinaryLayout.Mutable
                || flags != 0 && binRef.OrdinaryBinary is null)
                throw new InvalidOperationException(ResourceBinaryNames.Invalid);
            if ((flags & NativeWritableBinaryLayout.Volatile) != 0)
            {
                // Stored base can be stale after REAL relocation. Follow the
                // actual BinRef native pointer, as ERTS_GET_BITSTRING_REF does.
                baseFlags = (nuint)descriptor.Data;
                if (!binRef.OrdinaryBinary!.IsWritable)
                    block.Slab.Cells.WriteNumeric556([baseFlags], offset + ResourceBinaryNames.BaseWord);
            }
            // Align-down compensation is source-defined. Rebase to the genuine
            // leased range to avoid ever reading padding/outside native memory.
            Int128 bitOffset = ((Int128)(UInt128)baseFlags - (Int128)(nuint)descriptor.Data) * BitStringLayout.BitsPerByte + (Int128)(UInt128)start;
            Int128 size = (Int128)(UInt128)(end - start);
            if (bitOffset < 0 || bitOffset > (Int128)descriptor.Bytes * BitStringLayout.BitsPerByte - size)
                throw new InvalidOperationException(ResourceBinaryNames.Invalid);
            if (binRef.OrdinaryBinary is { } ordinary)
            {
                if (ordinary.BinaryPointer != binRef.Binary) throw new InvalidOperationException(ResourceBinaryNames.Invalid);
            }
            else binRef.Payload.ValidateRead524();

            return new(checked((long)bitOffset), checked((int)size));
        }
    }

    private ResourceBinaryDescriptor RequireResourceBitsDescriptor577(ProcessTermSequence block)
    {
        if (LiteralDomain800 is { IsSealed800: true } domain)
        {
            using ModuleLiteralRead read = domain.EnterRead800(block);

            return RequireImmutableModuleDescriptor805(block);
        }
        if (!Monitor.IsEntered(Gate))
            throw new InvalidOperationException(CellStorageNames.GateRequired);
        if (!ReferenceEquals(block.Owner, this))
            throw new InvalidOperationException(ProcessTermNames.ForeignRoot);
        if (!blocks.TryGetValue(block.Identity, out var active) || !ReferenceEquals(active, block)
            || !resourceBits577.TryGetValue(block.Identity, out var descriptor) || !ReferenceEquals(descriptor.Block, block))
            throw new ObjectDisposedException(nameof(ProcessTermSequence));
        if (block.Count != 0 || block.HeaderWords526 != ResourceBinaryNames.HeaderWords
            || block.RawPayloadWords556 != ResourceBinaryNames.DataWords
            || block.Slab.Cells.ReadHeader526(block.AllocationOffset526) != ResourceBinaryNames.Header)
            throw new InvalidOperationException(ResourceBinaryNames.Invalid);

        return descriptor;
    }

    internal bool TryGetResourceBitsDescriptor577(Term value, out ResourceBinaryDescriptor? descriptor)
    {
        if (!Monitor.IsEntered(Gate))
            throw new InvalidOperationException(CellStorageNames.GateRequired);
        descriptor = null;
        if (value is not BitString { OwnedStorage577: ProcessTermSequence block })
            return false;
        _ = ReadResourceBits577(block);
        descriptor = RequireResourceBitsDescriptor577(block);

        return true;
    }

    internal bool TryGetResourceBinaryNode577(Term value, out NativeOffheapHeader? node)
    {
        node = null;
        if (!TryGetResourceBitsDescriptor577(value, out var descriptor))
            return false;
        node = descriptor!.BinRef;

        return true;
    }

    private void MarkResourceBinaryNodes577(HashSet<Term> seen, bool major, HashSet<long> marked)
    {
        // Existing mark pass marks seen SubBits through Storage(value). Old raw
        // SubBits retained by minor still need their shared BinRef kept alive.
        foreach (BitString raw in seen.OfType<BitString>())
            if (raw.OwnedStorage577 is null && raw.ResourceBacking577.NativeStorage524 is OrdinaryBinaryBacking owner
                && owner.WritableBinding is { } binding && ReferenceEquals(binding.Heap, this)
                && blocks.TryGetValue(binding.BinRef.Block.Identity, out var live) && ReferenceEquals(live, binding.BinRef.Block))
                marked.Add(binding.BinRef.Block.Identity);
        foreach (ResourceBinaryDescriptor descriptor in resourceBits577.Values)
        {
            bool retained = marked.Contains(descriptor.Block.Identity)
                || !major && oldBlocks508.Contains(descriptor.Block.Identity);
            if (!retained)
                continue;
            _ = ReadResourceBits577(descriptor.Block);
            marked.Add(descriptor.BinRef.Block.Identity);
        }
    }

    private void ForgetResourceBinaryBlocks577(long[] dead)
    {
        foreach (long identity in dead)
            resourceBits577.Remove(identity);
    }

    private void RetireResourceBinaryDescriptors577() => resourceBits577.Clear();

    internal void RollbackResourceBinaryBlocks577(IReadOnlyList<ResourceBinaryDescriptor> created)
    {
        lock (Gate)
        {
            foreach (ResourceBinaryDescriptor descriptor in created)
            {
                if (descriptor.Published || !resourceBits577.Remove(descriptor.Block.Identity))
                    continue;
                if (blocks.TryGetValue(descriptor.Block.Identity, out var active) && ReferenceEquals(active, descriptor.Block))
                    ReleaseRegisteredHeader526(descriptor.Block);
            }
        }
    }
}
