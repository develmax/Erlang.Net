// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2001-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/sofs.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.SofsNames;
using static Erlang.SofsTypes;

namespace Erlang;

internal static class SofsBasic
{
    internal static Term Apply(SofsCall call)
    {
        if (call.Name == IsSofsSet)
            return CoreModules.Boolean(SofsValue.TryRead(call[0], out _));
        if (call.Name == Product)
            return MakeProduct(call).Export();

        bool ordered = call.Name is ToSets or ToExternal or TypeOf or NoElements or ConstantFunction or IsEqual or IsSet or IsEmptySet;
        SofsValue first = call.Read(0, ordered);
        switch (call.Name)
        {
            case ToExternal:
                return first.Data;
            case TypeOf:
                return first.Type;
            case ToSets:
                return Members(call, first);
            case NoElements:
                return Count(call, first);
            case IsSet:
                return CoreModules.Boolean(!first.Ordered);
            case IsEmptySet:
                return CoreModules.Boolean(first.IsEmpty);
            case ConstantFunction:
                if (first.Ordered)
                    throw call.Error(959);
                if (!SofsValue.TryRead(call[1], out var constant))
                    throw call.Error(956);
                if (first.Untyped)
                    return call[0];

                return new SofsValue(Cons.From(first.Items.Select(key => Term.Tuple(key, constant.Data))), Term.Tuple(first.Kind, constant.Type)).Export();
            case IsEqual:
                SofsValue second = call.Read(1, true);
                if (first.Ordered != second.Ordered)
                    throw call.Mismatch(first.Ordered ? 994 : 992);
                if (!Match(first.Kind, second.Kind))
                    throw call.Mismatch(first.Ordered ? 989 : 984);

                return CoreModules.Boolean(first.Data.NumericEquals(second.Data));
            default:
                return call.Arity == 1 ? Flatten(call, first).Export() : Combine(call, first, call.Read(1));
        }
    }

    private static ErlangException PrimitiveError(
        SofsCall call,
        string operation,
        int line,
        Term value
    )
    {
        using var frame = call.At(line).Enter(call.Context);

        return RuntimeExceptionCapture.Call(
            call.Context,
            new ErlangException(ErlangErrorReasons.BadArgument),
            call.Context.CaptureExecutionChain(),
            ErlangModuleNames.Module,
            operation,
            [value],
            true
        );
    }

    private static Term Count(SofsCall call, SofsValue set)
    {
        if (set.Ordered)
        {
            if (set.Kind is not TupleTerm)
                throw call.Error(687);
            if (set.Data is not TupleTerm tuple)
                throw PrimitiveError(
                    call,
                    ErlangModuleNames.TupleSize,
                    685,
                    set.Data
                );

            return Term.I(tuple.Items.Count);
        }

        long count = 0;
        Term rest = set.Data;
        while (rest is Cons cell)
        {
            count++;
            rest = cell.Tail;
        }
        if (rest is not Nil)
            throw PrimitiveError(
                call,
                ErlangModuleNames.Length,
                683,
                set.Data
            );

        return Term.I(count);
    }

    private static Term Members(SofsCall call, SofsValue set)
    {
        // from_external/2 accepts arbitrary payloads. Decomposition checks
        // shape lazily, retaining the helper's tail and reversed accumulator.
        var values = new List<Term>();
        if (!set.Ordered)
        {
            Term rest = set.Data;
            while (rest is Cons cell)
            {
                values.Add(SofsValue.Wrap(cell.Head, set.Kind).Export());
                rest = cell.Tail;
            }
            if (rest is not Nil)
            {
                Term reversed = Cons.From(values.AsEnumerable().Reverse());
                if (set.Kind is Cons { Tail: Nil } list)
                    throw new CollectionFrame(
                        Module,
                        ListOfSetsHelper,
                        3,
                        3219
                    ).Clause(call.Context, [rest, list.Head, reversed]);

                throw new CollectionFrame(
                    Module,
                    ListOfOrderedHelper,
                    3,
                    3224
                ).Clause(call.Context, [rest, set.Kind, reversed]);
            }

            return Cons.From(values);
        }
        if (set.Kind is not TupleTerm type)
            throw call.Error(660);
        if (set.Data is not TupleTerm tuple)
            throw PrimitiveError(
                call,
                ErlangBasicBifNames.TupleToList,
                658,
                set.Data
            );

        int common = Math.Min(tuple.Items.Count, type.Items.Count);
        for (int i = 0; i < common; i++)
            values.Add(SofsValue.Wrap(tuple.Items[i], type.Items[i]).Export());
        if (tuple.Items.Count != type.Items.Count)
        {
            Term data = Cons.From(tuple.Items.Skip(common));
            Term types = Cons.From(type.Items.Skip(common));
            Term reversed = Cons.From(values.AsEnumerable().Reverse());

            throw new CollectionFrame(
                Module,
                TupleOfSetsHelper,
                3,
                3229
            ).Clause(call.Context, [data, types, reversed]);
        }

        return new TupleTerm(values);
    }

    private static SofsValue Flatten(SofsCall call, SofsValue sets)
    {
        if (call.Name == Intersection && sets.IsEmpty)
            throw call.Error(1197);
        if (sets.Untyped && call.Name != Intersection)
            return sets;
        if (sets.Kind is not Cons { Tail: Nil } nested)
            throw call.Error(call.Name switch
            {
                Union => 1167,
                Intersection => 1202,
                _ => 1234
            });

        if (call.Name == CanonicalRelation)
        {
            if (nested.Head is Atom { Name: AnyType })
                return SofsValue.Empty;
            var entries = from set in sets.Items from item in Cons.Items(set) select Term.Tuple(item, set);

            return new SofsValue(Cons.From(entries.OrderBy(static pair => pair)), Term.Tuple(nested.Head, sets.Kind));
        }

        return new SofsValue(call.Name == Union ? SofsOrd.Flatten(sets.Data) : SofsOrd.Common(sets.Data), nested.Head);
    }

    private static Term Combine(SofsCall call, SofsValue left, SofsValue right)
    {
        Term kind = Unify(left.Kind, right.Kind) ?? throw call.Mismatch(call.Name switch
        {
            Union => 756,
            Intersection => 779,
            Difference => 803,
            SymmetricDifference => 827,
            SymmetricPartition => 858,
            IsSubset => 1025,
            _ => 1138
        });

        return call.Name switch
        {
            IsSubset => CoreModules.Boolean(SofsOrd.Compare(left.Data, right.Data).All(static row => row.Side >= 0)),
            IsDisjoint => CoreModules.Boolean(SofsOrd.Compare(left.Data, right.Data).All(static row => row.Side != 0)),
            SymmetricPartition => SofsOrd.Partition(left.Data, right.Data, kind),
            _ => new SofsValue(SofsOrd.Merge(left.Data, right.Data, call.Name), kind).Export()
        };
    }

    private static SofsValue MakeProduct(SofsCall call)
    {
        if (call.Arity == 1)
        {
            if (call[0] is not TupleTerm tuple)
                throw call.Clause();
            if (tuple.Items.Count == 2)
                return MakeProduct(call with { Args = tuple.Items });
            if (tuple.Items.Count == 0)
                throw call.Error(920);

            var sets = new SofsValue[tuple.Items.Count];
            for (int i = 0; i < sets.Length; i++)
            {
                if (!SofsValue.TryRead(tuple.Items[i], out sets[i]) || sets[i].Ordered)
                    throw call.Error(929);
            }
            if (sets.Any(static value => value.IsEmpty))
                return SofsValue.Empty;

            return new SofsValue(Cons.From(SofsOrd.Cartesian(sets)), new TupleTerm(sets.Select(static set => set.Kind)));
        }

        SofsValue first = call.Read(0);
        SofsValue second = call.Read(1);
        if (first.Untyped || second.Untyped)
            return first.Untyped ? first : second;

        return new SofsValue(Cons.From(SofsOrd.Cartesian([first, second])), Term.Tuple(first.Kind, second.Kind));
    }
}
