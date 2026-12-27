using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Erlang;

// Complete source-sized magic Binary + actual BMData/ACTrie/node/tables.
// Reader/producer authority belongs to BinaryProgramBacking, not this view.
internal sealed unsafe class BinaryProgramArena
{
    private nint memory;
    private readonly nint allocationBase;
    private readonly nuint allocationBytes;
    private nuint cursor;
    private long allocatedNodes;
    internal BinaryArenaKind Kind598 { get; }
    internal bool IsAllocated598 => Volatile.Read(ref memory) != 0;
    internal nuint AllocationBytes598 => allocationBytes;

    // OTP 29.2.1 x64 charges the AC counter and root pointer, without
    // our inline SIMD root-byte cache. The physical arena still owns it.
    internal long HeapPressureWords => OtpOriginalSize / IntPtr.Size;

    private long OtpOriginalSize
    {
        get
        {
            int localBytes = Kind598 == BinaryArenaKind.AhoCorasick
                ? BinaryArenaNames.AcTrieBytes - BinaryArenaNames.AcRootByteCountOffset : 0;

            return checked((long)allocationBytes - BinaryArenaNames.BinaryBytesOffset - localBytes);
        }
    }
    internal nint Binary598
    {
        get
        {
            RequireLive598();

            return memory;
        }
    }
    internal nint Data598
    {
        get
        {
            RequireLive598();

            return memory + BinaryArenaNames.PrefixBytes;
        }
    }
    internal static nint BmDestructor598 => (nint)(delegate* unmanaged[Cdecl]<nint, int>)&CleanupBm;
    internal static nint AcDestructor598 => (nint)(delegate* unmanaged[Cdecl]<nint, int>)&CleanupAc;

    internal BinaryProgramArena(BinaryArenaKind kind, long totalPatternBytes, int singleLength)
    {
        if (IntPtr.Size != BinaryArenaNames.PointerBytes || sizeof(NativeResourceMagicHeader) != BinaryArenaNames.PrefixBytes
            || sizeof(BinaryBmData) != BinaryArenaNames.BmBytes || sizeof(BinaryAcTrie) != BinaryArenaNames.AcTrieBytes
            || sizeof(BinaryAcNode) != BinaryArenaNames.AcNodeBytes || BmDestructor598 == AcDestructor598
            || Marshal.OffsetOf<BinaryAcNode>(nameof(BinaryAcNode.Transitions)).ToInt32() != BinaryArenaNames.AcTransitionsOffset
            || Marshal.OffsetOf<BinaryAcTrie>(nameof(BinaryAcTrie.Counter)).ToInt32() != BinaryArenaNames.AcCounterOffset
            || Marshal.OffsetOf<BinaryAcTrie>(nameof(BinaryAcTrie.Root)).ToInt32() != BinaryArenaNames.AcRootOffset
            || Marshal.OffsetOf<BinaryAcTrie>(nameof(BinaryAcTrie.RootByteCount)).ToInt32() != BinaryArenaNames.AcRootByteCountOffset
            || Marshal.OffsetOf<BinaryAcTrie>(nameof(BinaryAcTrie.RootBytes)).ToInt32() != BinaryArenaNames.AcRootBytesOffset)
            throw new PlatformNotSupportedException(BinaryArenaNames.Invalid);
        Kind598 = kind;
        nuint payload;
        try
        {
            checked
            {
                if (kind == BinaryArenaKind.BoyerMoore)
                {
                    if (singleLength <= 0) throw new ErlangException(ErlangErrorReasons.BadArgument);
                    payload = Align598(BinaryArenaNames.BmBytes) + Align598((nuint)singleLength);
                    if (singleLength > 1)
                        payload += Align598((nuint)singleLength * (nuint)sizeof(nint))
                            + Align598(BinaryArenaNames.Alphabet * (nuint)sizeof(nint));
                }
                else
                {
                    if (totalPatternBytes <= 0) throw new ErlangException(ErlangErrorReasons.BadArgument);
                    payload = Align598(BinaryArenaNames.AcTrieBytes)
                        + Align598(BinaryArenaNames.AcNodeBytes) * ((nuint)totalPatternBytes + 1);
                }
                allocationBytes = payload + BinaryArenaNames.PrefixBytes;
                if (allocationBytes > (nuint)nint.MaxValue) throw new OverflowException();
            }
        }
        catch (OverflowException)
        {
            throw new ErlangException(ErlangErrorReasons.SystemLimit);
        }
        void* selected = NativeMemory.AllocZeroed(allocationBytes);
        if (selected == null) throw new OutOfMemoryException();
        memory = allocationBase = (nint)selected;
        var prefix = (NativeResourceMagicHeader*)selected;
        prefix->Flags = NativeResourceMagic.Magic;
        prefix->ApparentSize = payload;
        prefix->OriginalSize = allocationBytes - BinaryArenaNames.BinaryBytesOffset;
        prefix->Destructor = kind == BinaryArenaKind.BoyerMoore ? BmDestructor598 : AcDestructor598;
        prefix->Allocator = BinaryArenaNames.AllocatorDispatch;
        cursor = (nuint)BinaryArenaNames.PrefixBytes;
    }

    private static nuint Align598(nuint count) => checked((count + BinaryArenaNames.PointerBytes - 1) & ~(nuint)(BinaryArenaNames.PointerBytes - 1));

    private nint Allocate598(nuint bytes)
    {
        RequireLive598();
        nuint count = Align598(bytes), at = cursor;
        if (count > allocationBytes - at) throw new InvalidOperationException(BinaryArenaNames.Invalid);
        cursor = checked(at + count);

        return memory + (nint)at;
    }

    internal void BeginBm598(int length)
    {
        if (Kind598 != BinaryArenaKind.BoyerMoore) throw new InvalidOperationException(BinaryArenaNames.Invalid);
        var bm = (BinaryBmData*)Allocate598((nuint)sizeof(BinaryBmData));
        bm->Length = length;
        bm->Needle = Allocate598((nuint)length);
        if (length > 1)
        {
            bm->GoodShift = Allocate598(checked((nuint)length * (nuint)sizeof(nint)));
            bm->BadShift = Allocate598(BinaryArenaNames.Alphabet * (nuint)sizeof(nint));
        }
    }

    internal void WriteNeedle598(int index, byte value)
    {
        var bm = Bm598();
        if ((uint)index >= (nuint)bm->Length) throw new ArgumentOutOfRangeException(nameof(index));
        ((byte*)bm->Needle)[index] = value;
    }

    internal byte Needle598(int index)
    {
        var bm = Bm598();
        if ((uint)index >= (nuint)bm->Length) throw new ArgumentOutOfRangeException(nameof(index));

        return ((byte*)bm->Needle)[index];
    }

    internal int BmLength598 => checked((int)Bm598()->Length);

    internal void SetGood598(int index, long value) => *Shift598(true, index) = (nint)value;

    internal void SetBad598(int index, long value) => *Shift598(false, index) = (nint)value;

    internal long Good598(int index) => *Shift598(true, index);

    internal long Bad598(byte index) => *Shift598(false, index);

    private nint* Shift598(bool good, int index)
    {
        var bm = Bm598();
        long limit = good ? bm->Length : BinaryArenaNames.Alphabet;
        if (bm->Length <= 1 || index < 0 || index >= limit) throw new InvalidOperationException(BinaryArenaNames.Invalid);
        nint pointer = good ? bm->GoodShift : bm->BadShift;
        RequireRange598(pointer, checked((nuint)limit * (nuint)sizeof(nint)));

        return (nint*)pointer + index;
    }

    private BinaryBmData* Bm598()
    {
        if (Kind598 != BinaryArenaKind.BoyerMoore) throw new InvalidOperationException(BinaryArenaNames.Invalid);
        var bm = (BinaryBmData*)Data598;
        if (bm->Length <= 0) throw new InvalidOperationException(BinaryArenaNames.Invalid);
        RequireRange598(bm->Needle, (nuint)bm->Length);

        return bm;
    }

    internal void BeginAc598()
    {
        if (Kind598 != BinaryArenaKind.AhoCorasick) throw new InvalidOperationException(BinaryArenaNames.Invalid);
        var trie = (BinaryAcTrie*)Allocate598((nuint)sizeof(BinaryAcTrie));
        trie->Root = NewAcNode598(0, 0);
        trie->RootByteCount = 0;
    }

    internal void RecordRootByte598(byte value)
    {
        var trie = Trie598();
        // Pinned ac_add_one_pattern stores the first16 distinct root edges,
        // then keeps17 as the disabled-root-SIMD sentinel, even after more edges.
        if (trie->RootByteCount <= BinaryArenaNames.AcRootSimdMax)
        {
            if (trie->RootByteCount < BinaryArenaNames.AcRootSimdMax)
                trie->RootBytes[(int)trie->RootByteCount] = value;
            trie->RootByteCount++;
        }
    }

    internal nint AcRoot598 => Trie598()->Root;

    internal uint NextPattern598()
    {
        var trie = Trie598();

        return trie->Counter = checked(trie->Counter + 1);
    }

    internal nint NewAcNode598(uint depth, nint failure)
    {
        nint pointer = Allocate598((nuint)sizeof(BinaryAcNode));
        var node = (BinaryAcNode*)pointer;
        node->Depth = depth;
        node->Failure = failure;
        allocatedNodes++;

        return pointer;
    }

    internal nint Transition598(nint node, byte input)
    {
        var source = Node598(node);
        nint target = (nint)source->Transitions[input];
        if (target != 0) _ = Node598(target);

        return target;
    }

    internal void SetTransition598(nint node, byte input, nint target)
    {
        _ = Node598(target);
        Node598(node)->Transitions[input] = (ulong)target;
    }

    internal uint Depth598(nint node) => Node598(node)->Depth;

    internal int Final598(nint node) => Node598(node)->Final;

    internal void SetFinal598(nint node, int value) => Node598(node)->Final = value;

    internal nint Failure598(nint node)
    {
        nint failure = Node598(node)->Failure;
        if (failure != 0) _ = Node598(failure);

        return failure;
    }

    internal void SetFailure598(nint node, nint failure)
    {
        _ = Node598(failure);
        Node598(node)->Failure = failure;
    }

    internal long Nodes598 => allocatedNodes;

    private BinaryAcTrie* Trie598()
    {
        if (Kind598 != BinaryArenaKind.AhoCorasick) throw new InvalidOperationException(BinaryArenaNames.Invalid);

        return (BinaryAcTrie*)Data598;
    }

    private BinaryAcNode* Node598(nint pointer)
    {
        RequireRange598(pointer, (nuint)sizeof(BinaryAcNode));
        nint first = Data598 + BinaryArenaNames.AcTrieBytes;
        nint distance = pointer - first;
        if (distance < 0 || distance % BinaryArenaNames.AcNodeBytes != 0
            || distance / BinaryArenaNames.AcNodeBytes >= allocatedNodes)
            throw new InvalidOperationException(BinaryArenaNames.Invalid);

        return (BinaryAcNode*)pointer;
    }

    private void RequireRange598(nint pointer, nuint size)
    {
        RequireLive598();
        nuint offset = unchecked((nuint)(pointer - memory));
        if (offset < BinaryArenaNames.PrefixBytes || offset > allocationBytes || size > allocationBytes - offset)
            throw new InvalidOperationException(BinaryArenaNames.Invalid);
    }

    private void RequireLive598()
    {
        if (memory == 0) throw new ObjectDisposedException(BinaryArenaNames.Closed);
        if (memory != allocationBase) throw new InvalidOperationException(BinaryArenaNames.Invalid);
        var h = (NativeResourceMagicHeader*)memory;
        if (h->Flags != NativeResourceMagic.Magic || h->OriginalSize != allocationBytes - BinaryArenaNames.BinaryBytesOffset
            || h->ApparentSize != allocationBytes - BinaryArenaNames.PrefixBytes
            || h->Destructor != (Kind598 == BinaryArenaKind.BoyerMoore ? BmDestructor598 : AcDestructor598))
            throw new InvalidOperationException(BinaryArenaNames.Invalid);
    }

    internal NativeBinaryInfoRow ReadMagicInfo()
    {
        RequireLive598();
        var header = (NativeResourceMagicHeader*)memory;

        return new((ulong)(nuint)memory, checked((ulong)OtpOriginalSize), header->RefCount);
    }

    internal void BindNumbers598(IReadOnlyList<uint> words)
    {
        RequireLive598();
        if (words.Count != ReferenceIdentityLayout.LocalWords || (words[1] & ReferenceNumberLayout.MagicMarker) == 0)
            throw new InvalidOperationException(BinaryArenaNames.Invalid);
        var prefix = (NativeResourceMagicHeader*)memory;
        prefix->Ref0 = words[0];
        prefix->Ref1 = words[1];
        prefix->Ref2 = words[2];
    }

    internal IReadOnlyList<uint> ReadNumbers598()
    {
        RequireLive598();
        var prefix = (NativeResourceMagicHeader*)memory;
        if ((prefix->Ref1 & ReferenceNumberLayout.MagicMarker) == 0) throw new InvalidOperationException(BinaryArenaNames.Invalid);

        return new uint[] { prefix->Ref0, prefix->Ref1, prefix->Ref2 };
    }

    internal void WritePhysicalRefs598(long count)
    {
        RequireLive598();
        if (count < 0) throw new InvalidOperationException(BinaryArenaNames.Invalid);
        ((NativeResourceMagicHeader*)memory)->RefCount = checked((nint)count);
    }

    internal void ValidatePhysicalRefs598(long count)
    {
        RequireLive598();
        if (((NativeResourceMagicHeader*)memory)->RefCount != count) throw new InvalidOperationException(BinaryArenaNames.Invalid);
    }

    // Caller owns the backing admission monitor. Detach before any late Host
    // release can write the native prefix; real free occurs outside monitors.
    internal nint DetachForRetirement598()
    {
        RequireLive598();

        return Interlocked.Exchange(ref memory, 0);
    }

    internal void FreeDetachedAllocation598(nint selected)
    {
        if (selected != allocationBase || Volatile.Read(ref memory) != 0) throw new InvalidOperationException(BinaryArenaNames.Invalid);
        nint destructor = Kind598 == BinaryArenaKind.BoyerMoore ? BmDestructor598 : AcDestructor598;
        if (((delegate* unmanaged[Cdecl]<nint, int>)destructor)(selected) != 1)
            throw new InvalidOperationException(BinaryArenaNames.Invalid);
        NativeMemory.Free((void*)selected);
    }

    internal void FreeActualArena598() => FreeDetachedAllocation598(DetachForRetirement598());

    // Pinned cleanup_my_data_bm/ac return1; common magic-binary free owns the
    // actual arena allocation. These are not NIF resource-type callbacks.
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int CleanupBm(nint binary) => 1;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static int CleanupAc(nint binary) => 1;
}
