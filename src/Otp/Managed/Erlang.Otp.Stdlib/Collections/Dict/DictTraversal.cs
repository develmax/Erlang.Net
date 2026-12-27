// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2000-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/dict.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.DictNames;

namespace Erlang;

internal static class DictTraversal
{
    private static Term InvalidCall(Term function, IReadOnlyList<Term> args)
        => function is FunctionTerm
            ? Term.Tuple(Term.A(ErlangErrorReasons.BadArity), Term.Tuple(function, Cons.From(args)))
            : Term.Tuple(Term.A(ErlangErrorReasons.BadFunction), function);

    internal static ValueTask<Term> Callback(
        ProcessContext context,
        CollectionFrame frame,
        Term function,
        IReadOnlyList<Term> args
    )
    {
        if (function is FunctionTerm callback && callback.Arity == args.Count)
            return frame.Invoke(context, function, args);

        // A bad call in non-tail position includes both its failing call site
        // and the return continuation at the same source line.
        using var continuation = frame.Enter(context);

        throw frame.Error(context, InvalidCall(function, args));
    }

    private static bool LeftSmaller(Term left, Term right) =>
        LinearHash.Is(left, Module) && LinearHash.Is(right, Module)
        && TermOrder.Compare(((TupleTerm)left).Items[LinearHashLayout.Size],
            ((TupleTerm)right).Items[LinearHashLayout.Size]) < 0;

    internal static async ValueTask<Term> FoldEntries(
        ProcessContext context,
        string operation,
        IReadOnlyList<Term> args
    )
    {
        bool merge = operation == Merge;
        bool leftSmaller = merge && LeftSmaller(args[1], args[2]);
        Term source = leftSmaller ? args[1] : args[^1];
        Term acc = merge ? (leftSmaller ? args[2] : args[1]) : operation == Fold ? args[1] : Nil.Value;
        TupleTerm table = DictModule.Record(context, source, DictFrames.FoldRecord);
        bool valid = operation != Fold || args[0] is FunctionTerm { Arity: 3 };
        if (valid && table.Items[LinearHashLayout.Size].Equals(Term.I(0)))
            return acc;

        using var segments = DictFrames.FoldSegments.Enter(context);
        using var segment = DictFrames.FoldSegment.Enter(context);
        foreach (Term bucket in LinearHash.FoldBuckets(table))
        {
            Term rest = bucket;
            while (rest is Cons { Head: Cons entry } cell)
            {
                await context.ReduceAsync();
                Term key = entry.Head;
                Term value = entry.Tail;
                acc = operation switch
                {
                    ToList => new Cons(Term.Tuple(key, value), acc),
                    FetchKeys => new Cons(key, acc),
                    Merge => await MergeEntry(
                        context,
                        args[0],
                        key,
                        value,
                        acc,
                        leftSmaller
                    ),
                    _ => await Callback(
                        context,
                        DictFrames.FoldBucket,
                        args[0],
                        [key, value, acc]
                    )
                };
                rest = cell.Tail;
            }

            if (rest is not Nil || !valid)
                throw DictFrames.FoldBucketClause.Clause(context, [args[0], acc, rest]);
        }

        return acc;
    }

    private static async ValueTask<Term> MergeEntry(
        ProcessContext context,
        Term function,
        Term key,
        Term value,
        Term target,
        bool leftSmaller
    )
    {
        using var fold = DictFrames.FoldBucket.Enter(context);
        var bucket = new DictBucket(
            context,
            DictFrames.UpdateInitialSlot,
            target,
            key
        );
        if (bucket.Value is null)
            return bucket.Put(value);

        Term[] args = leftSmaller ? [key, value, bucket.Value] : [key, bucket.Value, value];
        using var caller = DictFrames.UpdateInitialCall.Enter(context);
        using var update = DictFrames.OnBucket.Enter(context);
        using var pending = bucket.HasPrefix ? DictFrames.UpdateInitialRest.Enter(context) : null;
        if (function is not FunctionTerm { Arity: 3 })
        {
            using var site = DictFrames.UpdateInitialFunction.Enter(context);

            throw (leftSmaller ? DictFrames.MergeLeft : DictFrames.MergeRight).Error(context, InvalidCall(function, args));
        }

        Term merged = await DictFrames.UpdateInitialFunction.Invoke(context, function, args);

        return bucket.Put(merged);
    }

    internal static async ValueTask<Term> Transform(ProcessContext context, string operation, IReadOnlyList<Term> args)
    {
        bool filter = operation == Filter;
        TupleTerm table = DictModule.Record(context, args[1], filter ? DictFrames.FilterRecord : DictFrames.MapRecord);
        Term function = args[0];
        bool valid = function is FunctionTerm { Arity: 2 };
        if (valid && table.Items[LinearHashLayout.Size].Equals(Term.I(0)))
            return table;

        if (!filter)
            return await MapValues(context, function, table);

        using var caller = DictFrames.FilterDict.Enter(context);
        using var segments = DictFrames.FilterSegments.Enter(context);
        using var buckets = DictFrames.FilterBuckets.Enter(context);

        async ValueTask<Term?> Apply(Term element)
        {
            if (element is not Cons entry)
                throw new ErlangException(ErlangErrorReasons.FunctionClause);
            Term result = await Callback(
                context,
                DictFrames.FilterBucket,
                function,
                [entry.Head, entry.Tail]
            );

            return result switch
            {
                Atom { Name: ErlangBooleanAtoms.True } => entry,
                Atom { Name: ErlangBooleanAtoms.False } => null,
                _ => throw DictFrames.FilterBucket.Case(context, result)
            };
        }

        void FinishBucket(Term rest, Term reversed, int removed)
        {
            if (rest is not Nil || !valid)
                throw DictFrames.FilterBucketClause.Clause(context, [function, rest, reversed, Term.I(removed)]);
        }

        return await LinearHash.Rewrite(
            context,
            table,
            Apply,
            reverseBuckets: false,
            filter: true,
            FinishBucket
        );
    }

    // Unlike filter, the map helper builds a list on return from recursive
    // calls. A previous segment, bucket or entry retains a distinct non-tail
    // continuation until traversal finishes. Repeated sites coalesce in ERTS.
    private static async ValueTask<Term> MapValues(ProcessContext context, Term function, TupleTerm table)
    {
        using var caller = DictFrames.MapDict.Enter(context);
        var fields = table.Items.ToArray();
        var segments = LinearHash.Tuple(fields[LinearHashLayout.Segments]).Items.ToArray();
        for (int i = 0; i < segments.Length; i++)
        {
            using var previous = i > 0 ? DictFrames.MapSegmentsRest.Enter(context) : null;
            using var segment = DictFrames.MapSegments.Enter(context);
            var buckets = LinearHash.Tuple(segments[i]).Items.ToArray();
            for (int j = 0; j < buckets.Length; j++)
            {
                using var pending = j > 0 ? DictFrames.MapBucketsRest.Enter(context) : null;
                using var bucket = DictFrames.MapBuckets.Enter(context);
                Term rest = buckets[j];
                var changed = new List<Term>();
                while (rest is Cons { Head: Cons entry } cell)
                {
                    await context.ReduceAsync();
                    using var prior = changed.Count > 0 ? DictFrames.MapBucketRest.Enter(context) : null;
                    var value = await Callback(
                        context,
                        DictFrames.MapBucket,
                        function,
                        [entry.Head, entry.Tail]
                    );
                    changed.Add(new Cons(entry.Head, value));
                    rest = cell.Tail;
                }

                if (rest is not Nil || function is not FunctionTerm { Arity: 2 })
                    throw DictFrames.MapBucketClause.Clause(context, [function, rest]);
                buckets[j] = Cons.From(changed);
            }
            segments[i] = new TupleTerm(buckets);
        }
        fields[LinearHashLayout.Segments] = new TupleTerm(segments);

        return new TupleTerm(fields);
    }
}
