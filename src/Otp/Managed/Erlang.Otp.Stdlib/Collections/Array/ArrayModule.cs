// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2006-2026. All Rights Reserved.
// Copyright 2006-2016 Richard Carlsson
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/array.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using System.Numerics;
using static Erlang.ArrayNames;
using static Erlang.ArrayFrames;

namespace Erlang;

internal static class ArrayModule
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(target =>
        {
            void Add(int arity, params string[] names)
            {
                foreach (string name in names)
                    target.RegisterReviewedManagedLibrary789(
                        Module,
                        name,
                        arity,
                        (context, args) => Invoke(context, name, args)
                    );
            }

            Add(0, New);
            Add(
                1,
                New,
                IsArray,
                Size,
                SparseSize,
                Default,
                ToList,
                SparseToList,
                FromList,
                ToOrddict,
                SparseToOrddict,
                FromOrddict,
                Concat,
                Fix,
                Relax,
                IsFix,
                Resize,
                Upgrade
            );
            Add(
                2,
                New,
                Get,
                Reset,
                FromList,
                FromOrddict,
                Concat,
                From,
                Map,
                SparseMap,
                Resize,
                Shift,
                Prepend,
                Append
            );
            Add(
                3,
                Set,
                From,
                Slice
            );
            foreach (int arity in new[] { 3, RangeArity })
                Add(
                    arity,
                    FoldLeft,
                    FoldRight,
                    SparseFoldLeft,
                    SparseFoldRight,
                    MapFoldLeft,
                    MapFoldRight,
                    SparseMapFoldLeft,
                    SparseMapFoldRight
                );
        });

    private static async ValueTask<Term> Invoke(ProcessContext context, string operation, IReadOnlyList<Term> args)
    {
        using var tail = context.EnterSourceTailCall(Module, operation);
        if (operation == New)
            return ArrayBuild.NewArray(context, args).Export();

        Term source = args[^1];
        Term fallback = Term.A(DefaultValue);
        switch (operation)
        {
            case FromList:
                return (await ArrayBuild.FromSequence(context, args[0], args.Count == 2 ? source : fallback)).Export();
            case FromOrddict:
                return (await ArrayBuild.FromPairs(context, args[0], args.Count == 2 ? source : fallback)).Export();
            case From:
                return (await ArrayBuild.Generate(
                    context,
                    args[0],
                    args[1],
                    args.Count == 3 ? source : fallback
                )).Export();
            case IsArray:
                return CoreModules.Boolean(source is TupleTerm t && ArrayRecord.IsHeader(t) && t.Items[SizeSlot] is Integer);
            case Size or Default or Fix or IsFix or Relax:
                return Header(context, operation, source);
            case Upgrade:
                return await ArrayUpgrade.Convert(context, source);
            case Concat:
                return args.Count == 1
                    ? await Concatenate(context, source)
                    : await Combine(context, args[0], args[1]);
            case SparseSize:
                return await Count(context, source);
            case Resize:
                {
                    Term size;
                    if (args.Count == 1)
                    {
                        using var caller = ResizeCall.Enter(context);
                        size = await Count(context, source);
                    }
                    else
                        size = args[0];

                    if (size is not Integer n || n.Value.Sign < 0
                        || !ArrayRecord.TryRead(source, out var array) || array.Length.Sign < 0)
                        throw Bad(context, ResizeError);

                    return ArrayResize.Resize(array, n.Value).Export();
                }
            case Get or Set or Reset:
                return Access(context, operation, args);
            case Shift or Slice or Append or Prepend:
                return Change(context, operation, args);
            default:
                return await ArrayWalk.Apply(context, operation, args);
        }
    }

    private static async ValueTask<Term> Count(ProcessContext context, Term array)
    {
        using var caller = SparseSizeCall.Enter(context);

        return await ArrayWalk.Apply(context, SparseSize, [array]);
    }

    private static Term Header(ProcessContext context, string operation, Term source)
    {
        if (source is not TupleTerm tuple || !ArrayRecord.IsHeader(tuple))
        {
            if (operation is Size or Default)
                throw Bad(context, operation == Size ? SizeError : DefaultError);
            var frame = operation == Fix ? FixClause : operation == Relax ? RelaxClause : IsFixClause;

            throw frame.Clause(context, [source]);
        }

        return operation switch
        {
            Size => tuple.Items[SizeSlot],
            Default => tuple.Items[DefaultSlot],
            IsFix => CoreModules.Boolean(tuple.Items[FixedSlot] is Atom { Name: ErlangBooleanAtoms.True }),
            Relax when tuple.Items[SizeSlot] is not Integer size || size.Value.Sign < 0 => throw RelaxClause.Clause(context, [source]),
            _ => ArrayTree.Replace(tuple, FixedSlot, CoreModules.Boolean(operation == Fix))
        };
    }

    private static Term Access(ProcessContext context, string operation, IReadOnlyList<Term> args)
    {
        if (args[0] is not Integer index || index.Value.Sign < 0 || !ArrayRecord.TryRead(args[^1], out ArrayRecord array))
            throw Bad(context, operation == Get ? GetError : operation == Set ? SetError : ResetError);

        if (index.Value >= array.Length)
        {
            if (array.IsFixed)
                throw Bad(context, operation == Get ? GetBounds : operation == Set ? SetBounds : ResetBounds);
            if (operation == Get)
                return array.Fallback;
            if (operation == Reset)
                return args[^1];
        }

        return operation switch
        {
            Get => ArrayTree.Get(array, index.Value),
            Set => ArrayTree.Put(array, index.Value, args[1]).Export(),
            _ => ArrayTree.Reset(array, index.Value).Export()
        };
    }

    private static Term Change(ProcessContext context, string operation, IReadOnlyList<Term> args)
    {
        if (operation == Shift && args[0] is Integer shift && shift.Value.IsZero && ArrayRecord.IsHeader(args[1]))
            return args[1];
        if (operation == Prepend && !ArrayRecord.IsHeader(args[1]))
            throw PrependClause.Clause(context, args);

        if (!ArrayRecord.TryRead(args[^1], out ArrayRecord array))
        {
            using var frame = operation == Prepend ? PrependCall.Enter(context) : null;

            throw Bad(context, operation == Slice ? SliceError : operation == Append ? AppendError : ShiftError);
        }

        switch (operation)
        {
            case Append:
                return ArrayTree.Put(array, array.Length, args[0]).Export();
            case Prepend:
                return ArrayTree.Put(ArrayResize.Shift(array, -1), 0, args[0]).Export();
            case Shift:
                if (args[0] is not Integer steps || steps.Value > array.Length)
                    throw Bad(context, ShiftError);

                return ArrayResize.Shift(array, steps.Value).Export();
            default:
                if (args[0] is not Integer start || start.Value.Sign < 0
                    || args[1] is not Integer count || count.Value.Sign < 0 || start.Value + count.Value > array.Length)
                    throw Bad(context, SliceError);

                return ArrayResize.Slice(array, start.Value, count.Value).Export();
        }
    }

    private static ValueTask<Term> Combine(ProcessContext context, Term left, Term right)
    {
        if (!ArrayRecord.TryRead(left, out ArrayRecord a) || !ArrayRecord.TryRead(right, out ArrayRecord b))
            throw Bad(context, ConcatError);

        return ArrayWalk.Join(context, a, b);
    }

    private static async ValueTask<Term> Concatenate(ProcessContext context, Term arrays)
    {
        if (arrays is not Cons first)
            throw Bad(context, ConcatListError);
        Term result = first.Head;
        Term rest = first.Tail;
        if (rest is not (Nil or Cons))
            throw ConcatListCase.Case(context, rest);

        bool initial = true;
        while (rest is Cons next)
        {
            await context.ReduceAsync();
            using var caller = (initial ? ConcatFirst : ConcatNext).Enter(context);
            result = await Combine(context, result, next.Head);
            rest = next.Tail;
            initial = false;
        }
        if (rest is not Nil)
        {
            var function = new FunctionTerm(2, (_, args) => Combine(context, args[1], args[0]));

            throw ConcatTail.Clause(context, [function, result, rest]);
        }

        return result;
    }
}
