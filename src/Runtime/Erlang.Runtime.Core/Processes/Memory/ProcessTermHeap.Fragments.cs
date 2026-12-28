namespace Erlang;

internal sealed partial class ProcessTermHeap
{
    private long fragmentCapacity;
    private long fragmentFreeWords;
    private long FragmentUsedWords => fragmentCapacity - fragmentFreeWords;
    internal long BifFragmentCapacity => Volatile.Read(ref fragmentCapacity);

    internal bool FragmentPressure(long continuations)
    {
        lock (Gate)
            return FragmentUsedWords + continuations > YoungFreeWords;
    }

    // erl_process_dict.c reserves the list and any copied pairs as one
    // HAlloc. If that request does not fit, give the entire graph a distinct
    // native slab. Its cells participate in ordinary rooting and relocation.
    internal ProcessTermSlab? ReserveDictionarySnapshot(int count, bool erase, long continuations)
    {
        int size = ProcessMemoryLayout.DictionaryListWords + (erase ? 0 : ProcessMemoryLayout.DictionaryPairWords);
        long words = (long)count * size;

        return ReserveBifWords(words, continuations);
    }

    // HAlloc makes a single placement decision for all cells in a request.
    // A later request can still fit in the remaining young space.
    internal ProcessTermSlab? ReserveBifWords(long words, long continuations)
        => ReserveBifStorage(words, continuations, fragmentOnly: false);

    // erl_arith.c uses HeapFragOnlyAlloc even when young space is available.
    // The numeric result has already been normalized, so this is the size
    // after OTP's maybe_shrink, including its real boxed header.
    private ProcessTermSlab? ReserveBifStorage(long words, long continuations, bool fragmentOnly)
    {
        if (words == 0 || words > ProcessTermNames.LastFibonacciSlabWords) return null;
        lock (Gate)
        {
            ObjectDisposedException.ThrowIf(closing, this);
            if (!fragmentOnly && YoungFreeWords >= words + continuations + ProcessMemoryLayout.ReservedHeapWords)
            {
                // A retained young arena can have enough total space but
                // no segment capable of storing an indivisible HAlloc.
                foreach (var slab in slabs)
                {
                    if (!slab.BifFragment && !slab.SourceLocations && !ReferenceEquals(slab, promotionSpace)
                        && slab.HasFreeRun((int)words))
                        return null;
                }
            }
            slabs.EnsureCapacity(checked(slabs.Count + 1));
            var fragment = new ProcessTermSlab((int)words, SlabStorage, AllocatorGatherNames.FragmentType) { FragmentOwner = this };
            slabs.Add(fragment);
            Interlocked.Add(ref capacityWords, words);
            Interlocked.Add(ref fragmentCapacity, words);
            fragmentFreeWords += words;

            return fragment;
        }
    }

    // If a raw borrow pinned a fragment, retain its backing and keep its
    // free space out of normal young allocation until a later evacuation.
    private void RefreshFragmentStorage()
    {
        if (fragmentCapacity == 0) return;
        long capacity = 0, free = 0;
        for (int index = slabs.Count - 1; index >= 0; index--)
        {
            var fragment = slabs[index];
            if (!fragment.BifFragment) continue;
            if (fragment.FreeWords == fragment.Cells.Length)
            {
                slabs.RemoveAt(index);
                allocationCandidates519.Clear();
                Interlocked.Add(ref capacityWords, -fragment.Cells.Length);
                fragment.Dispose();
                continue;
            }
            capacity += fragment.Cells.Length;
            free += fragment.FreeWords;
        }
        Volatile.Write(ref fragmentCapacity, capacity);
        fragmentFreeWords = free;
    }
}
