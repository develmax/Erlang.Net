namespace Erlang;

// Pure plan only. Caller must own actual snapshot/copy/atomic commit/retirement.
internal static class EtsCorePlanner
{
    internal static Term Key(TupleTerm row, long position)
        => position > 0 && position <= row.Items.Count ? row.Items[(int)position - 1] : throw new ErlangException(ErlangErrorReasons.BadArgument);

    internal static bool SameKey(Term left, Term right, EtsCoreTableKind kind)
        => kind == EtsCoreTableKind.OrderedSet ? TermOrder.Compare(left, right) == 0 : left.Equals(right);

    internal static IReadOnlyList<EtsCoreRow>? Plan(
        IReadOnlyList<TupleTerm> current,
        IReadOnlyList<TupleTerm> incoming,
        EtsCoreTableKind kind,
        long keyPosition,
        bool onlyNew,
        CancellationToken cancellation,
        ref EtsInsertWork work
    )
    {
        if (!Enum.IsDefined(kind)) throw new ArgumentOutOfRangeException(nameof(kind));
        foreach (var row in current) _ = Key(row, keyPosition);
        foreach (var row in incoming) _ = Key(row, keyPosition);
        if (onlyNew)
        {
            foreach (var row in incoming)
            {
                work.CheckMember();
                foreach (var old in current)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (SameKey(Key(row, keyPosition), Key(old, keyPosition), kind))
                    {
                        work.Reject();

                        return null;
                    }
                }
            }
        }

        var next = Enumerable.Range(0, current.Count).Select(index => new EtsCoreRow(false, index)).ToList();
        for (int index = 0; index < incoming.Count; index++)
        {
            cancellation.ThrowIfCancellationRequested();
            int rejectedCandidates = 0;
            TupleTerm row = incoming[index];
            Term key = Key(row, keyPosition);
            bool duplicate = false;
            for (int oldIndex = next.Count - 1; oldIndex >= 0; oldIndex--)
            {
                cancellation.ThrowIfCancellationRequested();
                var source = next[oldIndex];
                var old = source.Incoming ? incoming[source.Index] : current[source.Index];
                if (!SameKey(key, Key(old, keyPosition), kind)) continue;
                if (kind == EtsCoreTableKind.Set)
                {
                    // db_put_hash replaces a set row in place, even when the
                    // earlier row came from this same batch of inserts.
                    next[oldIndex] = new(true, index);
                    duplicate = true;
                    break;
                }
                if (kind == EtsCoreTableKind.OrderedSet) next.RemoveAt(oldIndex);
                else if (kind == EtsCoreTableKind.Bag)
                {
                    // Hash bags compare newest first and stop on the first
                    // equal object. Only unsuccessful same-key tests cost work.
                    if (row.Equals(old))
                    {
                        duplicate = true;
                        break;
                    }
                    rejectedCandidates++;
                }
            }
            work.Put(rejectedCandidates);
            if (!duplicate) next.Add(new(true, index));
        }
        cancellation.ThrowIfCancellationRequested();

        return next.AsReadOnly();
    }
}
