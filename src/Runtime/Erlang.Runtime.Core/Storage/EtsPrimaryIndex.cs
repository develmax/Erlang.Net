using System.Numerics;

namespace Erlang;
// This is the actual lookup/traversal/slot owner, not a report over ObjectOrder offsets.
internal sealed class EtsPrimaryIndex
{
    internal EtsCoreTableKind Kind { get; }
    internal int BucketCount { get; }
    internal int Mask { get; }
    internal EtsKeyGroup[][] Buckets { get; }
    internal EtsKeyGroup[] Ordered { get; }
    internal RuntimeEtsObjectSlot[] LiveRows { get; }
    internal LinkedList<RuntimeEtsObjectSlot> PhysicalRows { get; }
    internal Dictionary<long, RuntimeEtsObjectSlot> LiveObjects { get; }
    internal EtsKeyGroup[] Groups { get; }

    private EtsPrimaryIndex(
        EtsCoreTableKind kind,
        int buckets,
        int mask,
        EtsKeyGroup[][] directory,
        EtsKeyGroup[] ordered,
        EtsKeyGroup[] groups,
        RuntimeEtsObjectSlot[] live,
        LinkedList<RuntimeEtsObjectSlot> physical,
        Dictionary<long, RuntimeEtsObjectSlot> objects
    )
    {
        Kind = kind;
        BucketCount = buckets;
        Mask = mask;
        Buckets = directory;
        Ordered = ordered;
        Groups = groups;
        LiveRows = live;
        PhysicalRows = physical;
        LiveObjects = objects;
    }

    internal int Slot(ulong hash)
    {
        int candidate = (int)(hash & (ulong)Mask);

        return candidate >= BucketCount ? candidate & (Mask >> 1) : candidate;
    }

    internal EtsKeyGroup? Find(Term key, ulong hash, Func<EtsKeyGroup, Term> readKey)
    {
        if (Kind == EtsCoreTableKind.OrderedSet)
        {
            int first = 0, last = Ordered.Length - 1;
            while (first <= last)
            {
                int middle = first + ((last - first) >> 1);
                int compare = TermOrder.Compare(key, readKey(Ordered[middle]));
                if (compare == 0) return Ordered[middle];
                if (compare < 0) last = middle - 1; else first = middle + 1;
            }

            return null;
        }
        foreach (var group in Buckets[Slot(hash)]) if (group.Hash == hash && readKey(group).Equals(key)) return group;

        return null;
    }

    internal static EtsPrimaryIndex Build(
        EtsPrimaryIndex? previous,
        IEnumerable<RuntimeEtsObjectSlot> source,
        RuntimeEtsCoreOptions options,
        bool fixedTable,
        Func<RuntimeEtsStoredObject, Term> readKey,
        Func<Term, ulong> hash,
        CancellationToken cancellation
    )
    {
        var builders = new List<EtsKeyGroupBuilder>();
        bool orderedSet = options.Kind == EtsCoreTableKind.OrderedSet;
        var integerGroups = new Dictionary<(BigInteger Key, ulong Hash), EtsKeyGroupBuilder>();
        var firstIntegerGroups = new Dictionary<BigInteger, EtsKeyGroupBuilder>();
        foreach (var slot in source)
        {
            cancellation.ThrowIfCancellationRequested();
            Term key = readKey(slot.Payload);
            ulong code = orderedSet ? 0 : hash(key);
            Integer? integerKey = orderedSet ? null : key as Integer;
            EtsKeyGroupBuilder? selected = null;
            if (integerKey is not null)
            {
                integerGroups.TryGetValue((integerKey.Value, code), out selected);
            }
            else
            {
                foreach (var candidate in builders)
                {
                    if ((orderedSet || candidate.Hash == code) &&
                        EtsCorePlanner.SameKey(candidate.Key, key, options.Kind))
                    {
                        selected = candidate;
                        break;
                    }
                }
            }

            if (selected is null)
            {
                selected = new(key, code);
                builders.Add(selected);
                if (integerKey is not null)
                {
                    integerGroups.Add((integerKey.Value, code), selected);
                    firstIntegerGroups.TryAdd(integerKey.Value, selected);
                }
            }

            selected.Rows.Add(slot);
        }
        var previousGroups = new List<EtsKeyGroup>();
        var consumed = new HashSet<EtsKeyGroupBuilder>(ReferenceEqualityComparer.Instance);
        if (previous is not null)
            foreach (var old in previous.Groups)
            {
                cancellation.ThrowIfCancellationRequested();
                Term oldKey = readKey(old.KeyPayload);
                EtsKeyGroupBuilder? next = null;
                if (!orderedSet && oldKey is Integer integerKey)
                {
                    firstIntegerGroups.TryGetValue(integerKey.Value, out next);
                }
                else
                {
                    foreach (var candidate in builders)
                    {
                        if (EtsCorePlanner.SameKey(oldKey, candidate.Key, options.Kind))
                        {
                            next = candidate;
                            break;
                        }
                    }
                }

                if (next is not null)
                {
                    previousGroups.Add(new(next.Hash, next.Rows.ToArray(), null));
                    consumed.Add(next);
                }
                else if (fixedTable && options.Kind != EtsCoreTableKind.OrderedSet)
                {
                    var actual = old.Tombstone ?? old.Rows.FirstOrDefault();
                    if (actual is not null) previousGroups.Add(new(old.Hash, Array.Empty<RuntimeEtsObjectSlot>(), actual));
                }
            }
        var selectedGroups = new List<EtsKeyGroup>(builders.Count + previousGroups.Count);
        // OTP scans a bucket to its tail for a missing key. Existing groups
        // retain their positions and new groups follow in insertion order.
        selectedGroups.AddRange(previousGroups);
        foreach (var created in builders)
        {
            if (!consumed.Contains(created))
            {
                selectedGroups.Add(new(created.Hash, created.Rows.ToArray(), null));
            }
        }

        int rows = builders.Sum(group => group.Rows.Count);
        int count = previous?.BucketCount ?? EtsIndexNames.InitialBuckets;
        if (!fixedTable)
        {
            while (count < rows) count = checked(count + 1);
            while (count > EtsIndexNames.InitialBuckets && rows < count / 2) count--;
        }
        int mask = EtsIndexNames.InitialBuckets - 1;
        while (mask < count - 1) mask = checked((mask << 1) | 1);
        var buckets = Enumerable.Range(0, count).Select(_ => new List<EtsKeyGroup>()).ToArray();
        var physical = new LinkedList<RuntimeEtsObjectSlot>();
        var objects = new Dictionary<long, RuntimeEtsObjectSlot>();
        var all = new List<EtsKeyGroup>();
        foreach (var group in selectedGroups)
        {
            cancellation.ThrowIfCancellationRequested();
            var live = new RuntimeEtsObjectSlot[group.Rows.Length];
            for (int i = 0; i < live.Length; i++)
            {
                var old = group.Rows[i];
                var slot = new RuntimeEtsObjectSlot(old.Id, old.Payload);
                slot.Link = physical.AddLast(slot);
                objects.Add(slot.Id, slot);
                live[i] = slot;
            }
            RuntimeEtsObjectSlot? tombstone = null;
            if (group.Tombstone is { } dead)
            {
                tombstone = new(dead.Id, dead.Payload);
                tombstone.Link = physical.AddLast(tombstone);
            }
            var owned = new EtsKeyGroup(group.Hash, live, tombstone);
            all.Add(owned);
            if (options.Kind != EtsCoreTableKind.OrderedSet)
            {
                int bucket = (int)(owned.Hash & (ulong)mask);
                if (bucket >= count) bucket &= mask >> 1;
                buckets[bucket].Add(owned);
            }
        }
        EtsKeyGroup[] ordered = options.Kind == EtsCoreTableKind.OrderedSet ? all.OrderBy(
            group => readKey(group.KeyPayload),
            Comparer<Term>.Create((left, right) => TermOrder.Compare(left, right))
        ).ToArray() : Array.Empty<EtsKeyGroup>();
        EtsKeyGroup[][] directory = buckets.Select(bucket => bucket.ToArray()).ToArray();
        EtsKeyGroup[] groups = options.Kind == EtsCoreTableKind.OrderedSet ? ordered : directory.SelectMany(bucket => bucket).ToArray();
        cancellation.ThrowIfCancellationRequested();

        return new(
            options.Kind,
            count,
            mask,
            directory,
            ordered,
            groups,
            groups.SelectMany(group => group.Rows).ToArray(),
            physical,
            objects
        );
    }
}
