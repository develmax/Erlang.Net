using System.Numerics;

namespace Erlang;

public sealed partial class ProcessDictionary
{
    // The hash index contains only registered pairs. A singleton has no cons
    // cells. Longer buckets own a list of the same tuples as the slot index.
    private readonly record struct Entry(Term Key, int PairSlot, uint Hash);
    private sealed record Bucket(Entry[] Entries, int Root);
    private Bucket?[] buckets = [];
    private readonly Stack<int> spareBucketRoots = new();

    // MAKE_HASH in erl_process_dict.c uses the small payload and atom table
    // index directly. Resolve other VM identities before taking the gate.
    private uint KeyHash(Term key)
    {
        if (key is Integer number && ProcessTermHeap.IsImmediateInteger559(number))
            return unchecked((uint)(long)number.Value);
        if (key is Atom atom)
            return (uint)context.Runtime.AtomNames.IndexOf(atom.Name);
        using var identities = context.Runtime.MapHashIdentityProvider(OtpMapHashLayoutProtocol.Append);

        return unchecked((uint)identities.Hash(key));
    }

    private static int HomeSize(int range) => 1 << BitOperations.Log2((uint)range);

    private static int BucketIndex(uint hash, int range)
    {
        uint home = (uint)HomeSize(range);
        uint index = hash & (2 * home - 1);

        return (int)(index < range ? index : index - home);
    }

    private IEnumerable<KeyValuePair<Term, Term>> DictionaryOrder()
    {
        if (frame is null) return data;

        return OrderedPairs();
    }

    private IEnumerable<KeyValuePair<Term, Term>> OrderedPairs()
    {
        // Each result in the ERTS forward scan is prepended to the list.
        for (int i = usedSlots - 1; i >= 0; i--)
        {
            if (buckets[i] is not { Entries: var entries }) continue;
            for (int j = entries.Length - 1; j >= 0; j--)
            {
                Term key = entries[j].Key;
                yield return new(key, data[key]);
            }
        }
    }

    private Bucket? BuildBucket(Entry[] entries, bool splitting = false, Bucket? suffix = null)
    {
        if (entries.Length == 0)
            return null;
        if (entries.Length == 1 && !splitting)
            return new(entries, -1);

        var owner = frame!;
        int root = spareBucketRoots.TryPop(out int spare) ? spare : owner.Reserve();
        try
        {
            Term tail = Nil.Value;
            int count = entries.Length;
            if (suffix is { Root: >= 0 })
            {
                tail = owner.Read(suffix.Root);
                count -= suffix.Entries.Length;
            }
            for (int i = count - 1; i >= 0; i--)
                tail = owner.CreateConsInto507(root, owner.Read(entries[i].PairSlot), tail);
            if (entries.Length > 1)
                return new(entries, root);
            // A split first constructs both lists and then unwraps singletons.
            // Their temporary cells remain genuine garbage until collection.
            ReleaseBucketRoot(root);

            return new(entries, -1);
        }
        catch
        {
            ReleaseBucketRoot(root);
            throw;
        }
    }

    private void ReleaseBucketRoot(int root)
    {
        if (root < 0) return;
        frame!.Clear(root);
        spareBucketRoots.Push(root);
    }

    private void ReplaceBucket(int index, Bucket? next)
    {
        var previous = buckets[index];
        buckets[index] = next;
        if (previous is not null)
            ReleaseBucketRoot(previous.Root);
    }

    private void InsertBucket(Entry entry)
    {
        int index = BucketIndex(entry.Hash, usedSlots);
        var prior = buckets[index];
        var next = prior is null
            ? new Bucket([entry], -1)
            : BuildBucket([entry, .. prior.Entries], suffix: prior);
        ReplaceBucket(index, next);
    }

    // ERTS checks the new value's tag when deciding whether a put moves
    // an entry. Replacing private storage can be necessary in either case.
    private bool KeepsBucketPosition(Term value)
    {
        var runtime = context.Runtime;

        return value switch
        {
            Pid pid => runtime.IsCurrentLocal(pid),
            PortTerm port => port.LocalIdentity is { } owner
                ? ReferenceEquals(owner, runtime.LocalIdentity)
                : port.WireIdentity == runtime.LocalIdentity.Snapshot,
            _ => ProcessTermHeap.IsDictionaryImmediate(value)
        };
    }

    private void UpdatePair(
        int keySlot,
        int valueSlot,
        uint hash,
        Term value
    )
    {
        var owner = frame!;
        Term key = owner.Read(keySlot);
        if (!context.TermHeap506.TryChangeImmediateValue(owner.Read(valueSlot), value))
        {
            int index = BucketIndex(hash, usedSlots);
            var prior = buckets[index]!;
            int replacement = spareBucketRoots.TryPop(out int spare) ? spare : owner.Reserve();
            try
            {
                owner.CreateDictionaryPair(replacement, key, value);
                Entry updated = new(key, replacement, hash);
                var next = BuildBucket(KeepsBucketPosition(value)
                    ? [.. prior.Entries.Select(entry => entry.PairSlot == valueSlot ? updated : entry)]
                    : [updated, .. prior.Entries.Where(entry => entry.PairSlot != valueSlot)]);
                ReplaceBucket(index, next);
                slots[key] = (keySlot, replacement, hash);
            }
            catch
            {
                ReleaseBucketRoot(replacement);
                throw;
            }
            ReleaseBucketRoot(valueSlot);
        }
        data[key] = value;
    }
}
