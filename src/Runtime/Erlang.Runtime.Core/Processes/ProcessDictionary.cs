using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace Erlang;

// Pre-release migration: all public snapshots detach after the dictionary gate
// is released. Explicit borrow roots protect values across that preparation.
public sealed partial class ProcessDictionary : IDictionary<Term, Term>, IReadOnlyDictionary<Term, Term>
{
    private readonly ProcessContext context;
    private readonly object gate = new();
    private Dictionary<Term, Term> data = new();
    private Dictionary<Term, (int Key, int Value, uint Hash)> slots = new();
    private ProcessTermFrame? frame;
    private bool closed;

    internal ProcessDictionary(ProcessContext context)
    {
        this.context = context;
        if (context.VmStorageBackingEnabled)
            frame = context.TermHeap506.Enter();
    }

    internal void ActivateGenuineVmExecution683()
    {
        while (true)
        {
            context.Cancellation.ThrowIfCancellationRequested();
            KeyValuePair<Term, Term>[] snapshot;
            lock (gate)
            {
                CheckOpen();
                if (frame is not null)
                    return;
                snapshot = data.ToArray();
            }
            ProcessTermFrame? selected = context.TermHeap506.Enter();
            try
            {
                var copied = new Dictionary<Term, Term>();
                var copiedSlots = new Dictionary<Term, (int Key, int Value, uint Hash)>();
                // Actual import, map planning and typed capture are outside D.
                foreach (var pair in snapshot)
                {
                    int keySlot = selected.Reserve(), valueSlot = selected.Reserve();
                    selected.SetPrepared(keySlot, pair.Key);
                    selected.SetPrepared(valueSlot, pair.Value);
                    Term key = selected.Read(keySlot);
                    Term value = selected.Read(valueSlot);
                    selected.CreateDictionaryPair(valueSlot, key, value);
                    copied.Add(key, value);
                    copiedSlots.Add(key, (keySlot, valueSlot, KeyHash(key)));
                }
                lock (gate)
                {
                    CheckOpen();
                    if (frame is not null)
                        return;
                    if (data.Count != snapshot.Length || snapshot.Any(pair =>
                        !data.TryGetValue(pair.Key, out Term? current) || !ReferenceEquals(current, pair.Value)))
                        continue;
                    // No callback can observe a partially projected index.
                    // On failure the staged frame retires with the new cells.
                    var staged = new Bucket?[arraySize];
                    frame = selected;
                    buckets = staged;
                    try
                    {
                        foreach (var pair in copiedSlots)
                            InsertBucket(new Entry(pair.Key, pair.Value.Value, pair.Value.Hash));
                    }
                    catch
                    {
                        frame = null;
                        buckets = [];
                        spareBucketRoots.Clear();
                        throw;
                    }
                    data = copied;
                    slots = copiedSlots;
                    selected = null;

                    return;
                }
            }
            finally
            {
                selected?.Dispose();
            }
        }
    }

    public Term this[Term key]
    {
        get => TryGetValue(key, out Term? value) ? value : throw new KeyNotFoundException();
        set => Set(
            key,
            value,
            false,
            false
        );
    }

    public int Count
    {
        get
        {
            lock (gate)
            {
                CheckOpen();

                return data.Count;
            }
        }
    }
    public bool IsReadOnly => false;
    public ICollection<Term> Keys => Snapshot().Select(pair => pair.Key).ToArray();
    public ICollection<Term> Values => Snapshot().Select(pair => pair.Value).ToArray();
    IEnumerable<Term> IReadOnlyDictionary<Term, Term>.Keys => Keys;
    IEnumerable<Term> IReadOnlyDictionary<Term, Term>.Values => Values;

    private Term Detach(Term value)
    {
        using PreparedTermTransfer? prepared = PrepareDetachedInput586(value, out Term portable);

        return portable;
    }

    private PreparedTermTransfer? PrepareDetachedInput586(Term value, out Term portable)
    {
        ProcessTermBorrow borrow;
        lock (gate)
        {
            CheckOpen();
            // A concurrent public writer during activation still uses its
            // original facade; the migration snapshot will retry if changed.
            if (frame is null)
            {
                portable = value;

                return null;
            }
            borrow = context.TermHeap506.Borrow(frame, value);
        }
        PreparedTermTransfer prepared = context.TermHeap506.PrepareBorrowAtomics586(borrow, false);
        portable = prepared.Portable;

        return prepared;
    }

    public bool ContainsKey(Term key)
    {
        Term portable = Detach(key);
        lock (gate)
        {
            CheckOpen();

            return data.ContainsKey(portable);
        }
    }

    public bool TryGetValue(Term key, [MaybeNullWhen(false)] out Term value)
    {
        Term portable = Detach(key);
        ProcessTermBorrow? borrow = null;
        lock (gate)
        {
            CheckOpen();
            if (!data.TryGetValue(portable, out Term? found))
            {
                value = null!;

                return false;
            }
            if (frame is null)
            {
                value = found;

                return true;
            }
            borrow = context.TermHeap506.Borrow(frame, found);
        }
        using PreparedTermTransfer prepared = context.TermHeap506.PrepareBorrowAtomics586(borrow, true);
        value = prepared.Portable;

        return true;
    }

    private bool Set(
        Term key,
        Term value,
        bool addOnly,
        bool duplicateReturnsFalse
    )
    {
        using PreparedTermTransfer? prepared = PrepareDetachedInput586(Term.Tuple(key, value), out Term portable);
        var pair = (TupleTerm)portable;
        Term portableKey = pair.Items[0], portableValue = pair.Items[1];
        while (true)
        {
            ProcessTermFrame? target;
            lock (gate)
            {
                CheckOpen();
                if (addOnly && data.ContainsKey(portableKey))
                {
                    if (duplicateReturnsFalse) return false;
                    throw new ArgumentException(nameof(key));
                }
                target = frame;
            }
            // All callable construction/rebinding over actual copied children
            // completes before D; these are temporary REAL process roots.
            bool reuseExport = RuntimeActorExecutionTurn.IsOwnedBy(context);
            using PreparedHeapImport? keyImport = target?.PrepareDictionaryImport(portableKey, reuseExport);
            using PreparedHeapImport? valueImport = target?.PrepareDictionaryImport(portableValue, reuseExport);
            uint hash = keyImport is null ? 0 : KeyHash(keyImport.Value);
            lock (gate)
            {
                CheckOpen();
                if (!ReferenceEquals(frame, target)) continue;
                bool exists = data.ContainsKey(portableKey);
                if (addOnly && exists)
                {
                    if (duplicateReturnsFalse) return false;
                    throw new ArgumentException(nameof(key));
                }
                if (target is null)
                {
                    data[portableKey] = portableValue;
                    if (!exists)
                        ResizeHostStorage(true);

                    return true;
                }
                if (slots.TryGetValue(portableKey, out var existing))
                {
                    UpdatePair(
                        existing.Key,
                        existing.Value,
                        existing.Hash,
                        valueImport!.Value
                    );

                    return true;
                }
                int keySlot = target.Reserve(), valueSlot = target.Reserve();
                try
                {
                    target.SetLocalGraph507(keySlot, keyImport!.Value);
                    Term storedKey = target.Read(keySlot);
                    // The process dictionary owns a two-element tuple per entry.
                    target.CreateDictionaryPair(valueSlot, storedKey, valueImport!.Value);
                    data.Add(storedKey, valueImport.Value);
                    try
                    {
                        slots.Add(storedKey, (keySlot, valueSlot, hash));
                        EntryAdded(new Entry(storedKey, valueSlot, hash));
                    }
                    catch
                    {
                        RollBackEntry(storedKey);
                        throw;
                    }
                }
                catch
                {
                    target.Clear(keySlot);
                    target.Clear(valueSlot);
                    throw;
                }

                return true;
            }
        }
    }

    public void Add(Term key, Term value) => Set(
        key,
        value,
        true,
        false
    );

    public bool TryAdd(Term key, Term value) => Set(
        key,
        value,
        true,
        true
    );

    public bool Remove(Term key)
    {
        Term portable = Detach(key);
        lock (gate)
        {
            CheckOpen();

            return RemoveUnderGate(portable);
        }
    }

    private bool RemoveUnderGate(Term key)
    {
        if (!data.ContainsKey(key))
            return false;
        if (frame is null)
        {
            data.Remove(key);
            ResizeHostStorage(false);
        }
        else
        {
            int index = BucketIndex(slots[key].Hash, usedSlots);
            var prior = buckets[index]!;
            int slot = slots[key].Value;
            var next = BuildBucket(prior.Entries.Where(entry => entry.PairSlot != slot).ToArray());
            ReplaceBucket(index, next);
            data.Remove(key);
            slots.Remove(key, out var removed);
            frame.Clear(removed.Key);
            frame.Clear(removed.Value);
            reusableDictionarySlots507.Push((removed.Key, removed.Value));
            EntryRemoved();
        }

        return true;
    }

    public void Clear()
    {
        lock (gate)
        {
            CheckOpen();
            data.Clear();
            ResetStorage();
            slots.Clear();
            reusableDictionarySlots507.Clear();
            if (frame is not null)
            {
                frame.Dispose();
                frame = context.TermHeap506.Enter();
            }
        }
    }

    public void Add(KeyValuePair<Term, Term> item) => Add(item.Key, item.Value);

    public bool Contains(KeyValuePair<Term, Term> item) => TryGetValue(item.Key, out Term? value) && value.Equals(item.Value);

    public bool Remove(KeyValuePair<Term, Term> item)
    {
        var pair = (TupleTerm)Detach(Term.Tuple(item.Key, item.Value));
        lock (gate)
        {
            CheckOpen();

            return data.TryGetValue(pair.Items[0], out Term? found) && found.Equals(pair.Items[1])
                && RemoveUnderGate(pair.Items[0]);
        }
    }

    public void CopyTo(KeyValuePair<Term, Term>[] array, int arrayIndex) => Snapshot().CopyTo(array, arrayIndex);

    public IEnumerator<KeyValuePair<Term, Term>> GetEnumerator() => ((IEnumerable<KeyValuePair<Term, Term>>)Snapshot()).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    // Erlang dictionary BIFs traverse the same buckets for host calls and
    // guest calls. Keep the IDictionary view in its original host order.
    internal KeyValuePair<Term, Term>[] SnapshotForBif() => Snapshot(erlangOrder: true);

    private KeyValuePair<Term, Term>[] Snapshot(bool erlangOrder = false)
    {
        ProcessTermBorrow? borrow;
        lock (gate)
        {
            CheckOpen();
            if (frame is null)
                return data.ToArray();
            // Only capture/register roots here. No external discovery, recipe
            // factory or detached-copy callback runs under the dictionary gate.
            var pairs = erlangOrder ? DictionaryOrder() : data;
            borrow = context.TermHeap506.Borrow(frame, Term.Tuple(pairs.SelectMany(pair => new[] { pair.Key, pair.Value }).ToArray()));
        }
        using PreparedTermTransfer prepared = context.TermHeap506.PrepareBorrowAtomics586(borrow, true);
        var copied = (TupleTerm)prepared.Portable;

        return Enumerable.Range(0, copied.Items.Count / 2).Select(index =>
            new KeyValuePair<Term, Term>(copied.Items[index * 2], copied.Items[index * 2 + 1])).ToArray();
    }

    private void CheckOpen() => ObjectDisposedException.ThrowIf(closed, this);

    internal void Close506()
    {
        lock (gate)
        {
            if (closed)
                return;
            closed = true;
            data.Clear();
            ResetStorage();
            slots.Clear();
            reusableDictionarySlots507.Clear();
            frame?.Dispose();
            frame = null;
        }
    }
}
