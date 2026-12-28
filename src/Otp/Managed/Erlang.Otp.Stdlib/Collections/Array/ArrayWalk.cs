// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2006-2026. All Rights Reserved.
// Copyright 2006-2016 Richard Carlsson
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/array.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using System.Numerics;
using static Erlang.ArrayNames;
using static Erlang.ArrayFrames;

namespace Erlang;

internal sealed class ArrayWalk
{
    private readonly ProcessContext context;
    private readonly ArrayRecord array;
    private readonly string operation;
    private readonly bool sparse;
    private readonly bool reverse;
    private readonly FunctionTerm? callback;
    private readonly ArrayMapFrames? map;
    private readonly ArrayFoldFrames fold;
    private Term accumulator;
    private ArrayRecord concatenation;

    private ArrayWalk(
        ProcessContext context,
        string operation,
        ArrayRecord array,
        FunctionTerm? callback,
        Term accumulator
    )
    {
        this.context = context;
        this.operation = operation;
        this.array = array;
        this.callback = callback;
        this.accumulator = accumulator;
        sparse = IsSparse(operation);
        reverse = IsReverse(operation);
        map = Mapping(operation);
        fold = reverse ? ArrayFoldFrames.Right : ArrayFoldFrames.Left;
    }

    private static bool IsReverse(string operation)
        => operation is FoldRight or SparseFoldRight or MapFoldRight or SparseMapFoldRight
            or ToList or SparseToList or ToOrddict or SparseToOrddict or SparseSize or Prepend;

    private static bool IsSparse(string operation)
        => operation is SparseFoldLeft or SparseFoldRight or SparseMapFoldLeft or SparseMapFoldRight
            or SparseMap or SparseToList or SparseToOrddict or SparseSize;

    private static ArrayMapFrames? Mapping(string operation) => operation switch
    {
        Map or MapFoldLeft => ArrayMapFrames.Left,
        MapFoldRight => ArrayMapFrames.Right,
        SparseMap or SparseMapFoldLeft => ArrayMapFrames.SparseLeft,
        SparseMapFoldRight => ArrayMapFrames.SparseRight,
        _ => null
    };

    internal static async ValueTask<Term> Apply(ProcessContext context, string operation, IReadOnlyList<Term> args)
    {
        bool mapper = operation is Map or SparseMap;
        bool range = args.Count == RangeArity;
        bool sparse = IsSparse(operation);
        bool usesFunction = args.Count > 1;
        FunctionTerm? callback = usesFunction ? args[range ? 2 : 0] as FunctionTerm : null;
        if (mapper && callback is not { Arity: 2 })
            throw Bad(context, sparse ? SparseMapError : MapError);

        using var caller = mapper ? (sparse ? SparseMapCall : MapCall).Enter(context) : null;
        ArrayMapFrames? map = Mapping(operation);
        var fold = IsReverse(operation) ? ArrayFoldFrames.Right : ArrayFoldFrames.Left;
        Term source = args[^1];
        bool header = source is TupleTerm tuple && ArrayRecord.IsHeader(tuple);
        bool hasSize = header && ((TupleTerm)source).Items[SizeSlot] is Integer;
        if (!range && !hasSize)
            throw Bad(context, map?.BadArray ?? (sparse ? fold.BadSparseArray : fold.BadArray));
        if (map is null && sparse && (!header || usesFunction && callback is not { Arity: 3 }))
            throw Bad(context, fold.BadSparseCallback);
        CollectionFrame error = map?.BadRange ?? fold.BadRange;
        if (!ArrayRecord.TryRead(source, out ArrayRecord array) || usesFunction && !mapper && callback is not { Arity: 3 })
            throw Bad(context, error);

        BigInteger low = 0;
        BigInteger high = array.Length - 1;
        if (range)
        {
            if (args[0] is not Integer from || from.Value.Sign < 0 || args[1] is not Integer to || to.Value >= array.Length)
                throw Bad(context, error);
            low = from.Value;
            high = to.Value;
        }

        Term initial = operation == SparseSize ? Term.I(0) : usesFunction && !mapper ? args[^2] : Nil.Value;
        var visitor = new ArrayWalk(
            context,
            operation,
            array,
            callback,
            initial
        );

        return await visitor.Run(low, high);
    }

    internal static ValueTask<Term> Join(ProcessContext context, ArrayRecord first, ArrayRecord second)
    {
        bool prepend = second.Length > first.Length && first.Fallback.Equals(second.Fallback);
        ArrayRecord source = prepend ? first : second;
        var visitor = new ArrayWalk(
            context,
            prepend ? Prepend : Append,
            source,
            null,
            Nil.Value
        )
        {
            concatenation = prepend ? second with { Fixed = first.Fixed } : first
        };

        return visitor.Run(0, source.Length - 1);
    }

    private async ValueTask<Term> Run(BigInteger low, BigInteger high)
    {
        if (low > high)
            return Result(array);

        low += array.Offset;
        high += array.Offset;
        using var caller = map?.Range.Enter(context);
        Term root = array.Flush();
        var stack = new Stack<ArrayCursor>();
        stack.Push(new ArrayCursor(
            root,
            0,
            array.Bits,
            low,
            high,
            reverse,
            map is not null,
            array.Fallback
        ));
        try
        {
            while (stack.TryPeek(out var cursor))
            {
                if (cursor.Finished)
                {
                    root = cursor.Finish();
                    stack.Pop().Dispose();
                    if (stack.TryPeek(out var parent))
                        parent.Advance(root);
                    continue;
                }

                await context.ReduceAsync();
                if (cursor.Bits == 0)
                {
                    Term value = cursor.Read(array.Fallback);
                    if (sparse && value.Equals(array.Fallback))
                    {
                        cursor.Advance(value);
                        continue;
                    }

                    var index = new Integer(cursor.Start + cursor.Position - array.Offset);
                    if (operation == SparseSize)
                        return new Integer(index.Value + 1);
                    cursor.Advance(await Visit(index, value, cursor.Empty));
                    continue;
                }

                Term node = cursor.Read(Nil.Value);
                if (sparse && node is Nil)
                {
                    cursor.Advance(node);
                    continue;
                }
                BigInteger start = cursor.Start + ((BigInteger)cursor.Position << cursor.Bits);
                var next = new ArrayCursor(
                    node,
                    start,
                    cursor.Bits - IndexBits,
                    low,
                    high,
                    reverse,
                    map is not null,
                    array.Fallback
                );
                stack.Push(next);
                EnterChild(cursor, next);
            }
        }
        finally
        {
            while (stack.TryPop(out var pending))
                pending.Dispose();
        }

        if (map is null)
            return Result(array);
        Term cache = ArrayTree.GetLeaf(
            array.CacheIndex,
            array.Bits,
            root,
            array.Fallback
        );

        return Result(array with { Elements = root, Cache = cache });
    }

    private void EnterChild(ArrayCursor parent, ArrayCursor child)
    {
        if (map is not null)
        {
            if (parent.Single)
                child.Enter(context, map.Single, null);
            else
                child.Enter(context, map.Many, parent.First ? map.First : parent.Last ? map.Last : map.Middle);
        }
        else if (!parent.Last)
        {
            CollectionFrame frame = parent.Empty
                ? parent.First ? fold.EmptyFirst : fold.EmptyMiddle
                : parent.First ? fold.First : fold.Middle;
            child.Enter(context, frame, null);
        }
    }

    private async ValueTask<Term> Visit(Integer index, Term value, bool empty)
    {
        switch (operation)
        {
            case ToList or SparseToList:
                accumulator = new Cons(value, accumulator);
                break;
            case ToOrddict or SparseToOrddict:
                accumulator = new Cons(Term.Tuple(index, value), accumulator);
                break;
            case Prepend:
                concatenation = ArrayTree.Put(ArrayResize.Shift(concatenation, -1), 0, value);
                break;
            case Append:
                concatenation = ArrayTree.Put(concatenation, concatenation.Length, value);
                break;
            case Map or SparseMap:
                {
                    using var caller = map!.Callback.Enter(context);
                    var frame = sparse ? SparseMapCallback : MapCallback;

                    return await frame.Invoke(context, callback!, [index, value]);
                }
            default:
                if (map is not null)
                {
                    Term result = await map.Callback.Invoke(context, callback!, [index, value, accumulator]);
                    if (result is not TupleTerm { Items.Count: 2 } pair)
                        throw map.Callback.Error(context, Term.Tuple(Term.A(ErlangErrorReasons.BadMatch), result));
                    accumulator = pair.Items[1];

                    return pair.Items[0];
                }
                accumulator = await (empty ? fold.EmptyLeaf : fold.Leaf).Invoke(context, callback!, [index, value, accumulator]);
                break;
        }

        return value;
    }

    private Term Result(ArrayRecord result) => operation switch
    {
        Map or SparseMap => result.Export(),
        Append or Prepend => concatenation.Export(),
        _ when map is not null => Term.Tuple(result.Export(), accumulator),
        _ => accumulator
    };
}
