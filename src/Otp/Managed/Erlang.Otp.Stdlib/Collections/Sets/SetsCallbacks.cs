// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2000-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/sets.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.SetsModule;
using static Erlang.SetsNames;

namespace Erlang;

internal static class SetsCallbacks
{
    internal static async ValueTask<Term> Apply(ProcessContext context, string operation, IReadOnlyList<Term> args)
    {
        Term source = args[^1];
        int arity = operation == Fold ? 2 : 1;
        if (args[0] is not FunctionTerm callback || callback.Arity != arity || !IsRepresentation(source))
        {
            var clause = operation switch
            {
                Fold => SetsFrames.FoldClause,
                Map => SetsFrames.MapClause,
                Filter => SetsFrames.FilterClause,
                _ => SetsFrames.FilterMapClause
            };

            throw clause.Clause(context, args);
        }

        if (operation == Fold)
        {
            bool map = source is MapTerm;
            using var segments = map ? null : SetsFrames.FoldSegments.Enter(context);
            using var segment = map ? null : SetsFrames.FoldSegment.Enter(context);
            var frame = map ? SetsFrames.MapFold : SetsFrames.FoldBucket;
            Term acc = args[1];
            foreach (Term item in Elements(context, source))
            {
                await context.ReduceAsync();
                acc = await frame.Invoke(context, callback, [item, acc]);
            }

            return acc;
        }

        return source is MapTerm
            ? await TransformMap(
                context,
                operation,
                callback,
                source
            )
            : await TransformLinear(
                context,
                operation,
                callback,
                (TupleTerm)source
            );
    }

    private static async ValueTask<Term> TransformLinear(
        ProcessContext context,
        string operation,
        FunctionTerm callback,
        TupleTerm table
    )
    {
        if (operation == Filter)
        {
            using var set = SetsFrames.FilterSet.Enter(context);
            using var segments = SetsFrames.FilterSegments.Enter(context);
            using var buckets = SetsFrames.FilterBuckets.Enter(context);

            async ValueTask<Term?> Keep(Term item)
            {
                Term result = await SetsFrames.FilterBucket.Invoke(context, callback, [item]);

                return Selected(
                    context,
                    operation,
                    item,
                    result,
                    SetsFrames.FilterBucket
                );
            }

            return await LinearHash.Rewrite(
                context,
                table,
                Keep,
                reverseBuckets: true,
                filter: true
            );
        }

        using var foldSegments = SetsFrames.FoldSegments.Enter(context);
        using var foldSegment = SetsFrames.FoldSegment.Enter(context);
        using var foldBucket = SetsFrames.FoldBucket.Enter(context);
        var frame = operation == Map ? SetsFrames.LinearMap : SetsFrames.LinearFilterMap;
        Term output = LinearHash.Empty(Record);
        foreach (Term item in Elements(context, table))
        {
            await context.ReduceAsync();
            Term result = await frame.Invoke(context, callback, [item]);
            if (Selected(
                context,
                operation,
                item,
                result,
                frame
            ) is { } key)
                output = Add(context, key, output);
        }

        return output;
    }

    private static async ValueTask<Term> TransformMap(
        ProcessContext context,
        string operation,
        FunctionTerm callback,
        Term source
    )
    {
        var (caller, frame) = operation switch
        {
            Map => (SetsFrames.MapTransform, SetsFrames.MapCallback),
            Filter => (SetsFrames.MapFilter, SetsFrames.MapPredicate),
            _ => (SetsFrames.MapFilterMap, SetsFrames.ListFilterMap)
        };
        using var scope = caller.Enter(context);
        var keys = new List<Term>();
        foreach (Term item in Elements(context, source))
        {
            await context.ReduceAsync();
            Term result = await frame.Invoke(context, callback, [item]);
            if (Selected(
                context,
                operation,
                item,
                result,
                frame
            ) is { } key)
                keys.Add(key);
        }

        return Canonical(context, keys);
    }

    private static Term? Selected(
        ProcessContext context,
        string operation,
        Term item,
        Term result,
        CollectionFrame frame
    )
    {
        if (operation == Map)
            return result;
        if (result is Atom { Name: ErlangBooleanAtoms.True })
            return item;
        if (result is Atom { Name: ErlangBooleanAtoms.False })
            return null;
        if (operation == FilterMap && result is TupleTerm { Items.Count: 2 } pair
            && pair.Items[0] is Atom { Name: ErlangBooleanAtoms.True })
            return pair.Items[1];
        if (frame == SetsFrames.MapPredicate)
            throw frame.Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadFilter), result));

        throw frame.Case(context, result);
    }
}
