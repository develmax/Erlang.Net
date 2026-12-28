using System.Numerics;
namespace Erlang;

internal static class AllocatorGatherTerms
{
    private static Term Number(ulong value) => new Integer(new BigInteger(value));

    private static TupleTerm Histogram(ulong[] slots) => Term.Tuple(slots.Select(Number).ToArray());

    internal static Term Histograms(AllocatorGatherRequest request, IReadOnlyList<AllocatorBlockWindow> blocks)
    {
        var groups = new Dictionary<(Term Identity, string Type), ulong[]>();
        foreach (var block in blocks)
        {
            var key = (block.Identity, block.Type);
            if (!groups.TryGetValue(key, out var slots))
            {
                slots = new ulong[request.Width];
                groups.Add(key, slots);
            }
            if (slots.Length == 0) continue;
            ulong relative = block.Bytes / request.Start;
            int bucket = relative == 0 ? 0 : AllocatorGatherNames.HistogramWordBits - BitOperations.LeadingZeroCount(relative);
            bucket = Math.Min(bucket, slots.Length - 1);
            slots[bucket] = checked(slots[bucket] + 1);
        }
        Term rows = Cons.From(groups.OrderBy(row => row.Key.Identity, Comparer<Term>.Create((a, b) => TermOrder.Compare(a, b))).ThenBy(row => row.Key.Type, StringComparer.Ordinal)
            .Select(row => Term.Tuple(row.Key.Identity, Term.A(row.Key.Type), Histogram(row.Value))));

        return Term.Tuple(request.Reference!, Term.I(0), rows);
    }

    internal static Term Carriers(AllocatorGatherRequest request, IReadOnlyList<AllocatorBlockWindow> blocks)
    {
        // Dedicated blocks have their own identity even for equal sizes.
        var groups = blocks.GroupBy(block => (object?)block.Carrier ?? block, ReferenceEqualityComparer.Instance);
        Term rows = Cons.From(groups.Select(group => CarrierRow(request, group)));

        return Term.Tuple(request.Reference!, rows);
    }

    private static Term CarrierRow(AllocatorGatherRequest request, IEnumerable<AllocatorBlockWindow> blocks)
    {
        AllocatorBlockWindow first = blocks.First();
        var slots = new ulong[request.Width];
        ulong capacity = first.Bytes;
        ulong occupied = 0;
        int count = 0;

        if (first.Carrier is { } carrier)
        {
            capacity = (ulong)carrier.Capacity;
            int cursor = 0;
            foreach (AllocatorBlockWindow block in blocks.OrderBy(b => b.Offset))
            {
                if (block.Offset < cursor)
                    throw new InvalidOperationException(AllocatorGatherNames.Membership);
                AddFree(slots, block.Offset - cursor, request.Start);
                cursor = block.Offset + NativeCarrierLayout.Aligned(checked((int)block.Bytes));
                occupied += block.Bytes;
                count++;
            }
            AddFree(slots, carrier.Capacity - cursor, request.Start);
        }
        else
        {
            count = 1;
            occupied = first.Bytes;
        }

        return Term.Tuple(
            Term.A(first.Allocator),
            Term.A(ErlangBooleanAtoms.False),
            Number(capacity),
            Term.I(0),
            Term.List(Term.Tuple(Term.A(first.Allocator), Term.I(count), Number(occupied))),
            Histogram(slots)
        );
    }

    private static void AddFree(ulong[] slots, int bytes, ulong start)
    {
        if (bytes <= 0 || slots.Length == 0 || start == 0)
            return;
        // gather_cinfo_scan uses twice the histogram base, then advances
        // one slot. Division is split to avoid unsigned multiplication overflow.
        ulong ratio = (ulong)bytes / start / 2;
        int index = AllocatorGatherNames.HistogramWordBits - BitOperations.LeadingZeroCount(ratio) + 1;
        slots[Math.Min(index, slots.Length - 1)]++;
    }
}
