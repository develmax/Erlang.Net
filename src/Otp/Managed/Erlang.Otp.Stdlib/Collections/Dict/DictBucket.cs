// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2000-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/dict.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.DictNames;

namespace Erlang;

// A dictionary bucket is a list of [K|V] cells. The value is the tail
// itself, even if it is not a proper list. New keys go at the far end.
internal sealed class DictBucket
{
    private readonly TupleTerm table;
    private readonly int slot;
    private readonly Term key;
    private readonly List<Term> prefix = new();
    private readonly Term suffix;
    internal Term? Value { get; }
    internal bool HasPrefix => prefix.Count != 0;

    internal DictBucket(
        ProcessContext context,
        CollectionFrame caller,
        Term source,
        Term key
    )
    {
        using (caller.Enter(context))
        {
            table = DictModule.Record(context, source, DictFrames.GetSlot);
            slot = LinearHash.Slot(table, key);
        }
        this.key = key;
        Term rest = LinearHash.Bucket(table, slot);
        while (rest is Cons cell)
        {
            if (cell.Head is Cons entry && key.Equals(entry.Head))
            {
                Value = entry.Tail;
                suffix = cell.Tail;

                return;
            }
            prefix.Add(cell.Head);
            rest = cell.Tail;
        }
        if (rest is not Nil)
            throw new ErlangException(ErlangErrorReasons.FunctionClause);
        suffix = Nil.Value;
    }

    internal TupleTerm Put(Term value, bool expand = true)
    {
        Term bucket = Cons.From(prefix, new Cons(new Cons(key, value), suffix));
        TupleTerm next = LinearHash.PutBucket(table, slot, bucket);

        return expand ? LinearHash.Expand(next, Value is null ? 1 : 0, Key) : next;
    }

    private static Term Key(Term entry)
        => entry is Cons cell ? cell.Head : throw new ErlangException(ErlangErrorReasons.FunctionClause);

    internal TupleTerm Remove()
    {
        if (Value is null)
            return LinearHash.Contract(table, 0);

        return LinearHash.Contract(LinearHash.PutBucket(table, slot, Cons.From(prefix, suffix)), 1);
    }
}
