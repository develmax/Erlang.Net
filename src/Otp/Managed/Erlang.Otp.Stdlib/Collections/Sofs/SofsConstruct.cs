// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2001-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/sofs.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.SofsNames;
using static Erlang.SofsTypes;

namespace Erlang;

internal static class SofsConstruct
{
    internal static Term Build(SofsCall call)
    {
        switch (call.Name)
        {
            case EmptySet:
                return SofsValue.Empty.Export();
            case FromExternal:
                return SofsValue.Wrap(call[0], call[1]).Export();
            case IsType:
                return CoreModules.Boolean(Valid(call[0]));
            case FromTerm:
                return From(call).Export();
            case FromSets:
                return Combine(call).Export();
            case Set:
                return Unordered(call).Export();
            case Relation:
                return Relate(call).Export();
            default:
                return BuildFunction(call).Export();
        }
    }

    private static SofsValue From(SofsCall call)
    {
        Term type = call.Arity == 1
            ? call[0] is Nil or Cons ? Term.List(Wildcard) : Wildcard
            : call[1];
        if (call.Arity == 2 && !Valid(type))
            throw call.Error(231);

        try
        {
            return Setify(call[0], type);
        }
        catch (ErlangException)
        {
            throw call.Error(call.Arity == 1 ? 178 : 228);
        }
    }

    private static SofsValue Unordered(SofsCall call)
    {
        Term type = call.Arity == 1 ? Term.List(Scalar) : call[1];
        if (type is not Cons { Tail: Nil } list)
            throw call.Error(349);
        try
        {
            return Setify(call[0], type);
        }
        catch (ErlangException)
        {
            throw call.Error(call.Arity == 1 ? 315 : list.Head is Atom { Name: not AnyType } ? 342 : 346);
        }
    }

    private static SofsValue Combine(SofsCall call)
    {
        if (call[0] is TupleTerm ordered)
        {
            var values = new List<Term>();
            var types = new List<Term>();
            foreach (Term item in ordered.Items)
            {
                if (!SofsValue.TryRead(item, out var set))
                    throw call.Error(402);
                values.Add(set.Data);
                types.Add(set.Type);
            }

            return new SofsValue(new TupleTerm(values), new TupleTerm(types), true);
        }
        if (call[0] is not (Nil or Cons))
            throw call.Error(407);

        Term kind = Wildcard;
        Term reversed = Nil.Value;
        Term rest = call[0];
        while (rest is Cons cell)
        {
            if (!SofsValue.TryRead(cell.Head, out var set))
                throw call.Error(395);
            kind = Unify(set.Type, kind) ?? throw call.Mismatch(395);
            reversed = new Cons(set.Data, reversed);
            rest = cell.Tail;
        }
        if (rest is not Nil)
            throw call.Error(395);

        return SofsValue.Unique(Cons.Items(reversed), kind);
    }

    private static SofsValue Relate(SofsCall call)
    {
        Term tuples = call[0];
        if (call.Arity == 1 && tuples is Nil)
            return new SofsValue(Nil.Value, Binary);
        if (call.Arity == 1 && tuples is not Cons { Head: TupleTerm })
            throw call.Error(442);

        try
        {
            Term requested = call.Arity == 2 ? call[1] : Term.I(((TupleTerm)((Cons)tuples).Head).Items.Count);
            if (requested is Integer size && size.Value > 0 && size.Value <= ErlangTupleLimits.MaximumArity)
                return SimpleRelation(tuples, new TupleTerm(Enumerable.Repeat<Term>(Scalar, (int)size.Value)));
            if (requested is not Cons { Tail: Nil } list)
                throw Invalid();
            Term kind = list.Head;
            if (kind is TupleTerm tuple && Valid(kind) && tuple.Items.All(static item => item is Atom))
                return SimpleRelation(tuples, tuple);

            var relation = TypedRows(tuples, kind);
            if (relation.Untyped && relation.IsEmpty)
                return relation;
            if (relation.Kind is not TupleTerm)
                throw Invalid();

            return relation;
        }
        catch (ErlangException)
        {
            throw call.Error(call.Arity == 1 ? 439 : 475);
        }
    }

    private static SofsValue SimpleRelation(Term tuples, TupleTerm type)
    {
        var relation = SofsValue.Unique(Cons.Items(tuples), type);
        if (relation.Items.Any(item => item is not TupleTerm tuple || tuple.Items.Count != type.Items.Count))
            throw Invalid();

        return relation;
    }

    private static SofsValue TypedRows(Term tuples, Term type)
    {
        Term reversed = Nil.Value;
        foreach (Term item in Cons.Items(tuples))
        {
            var row = Normalize(item, type, type);
            type = row.Kind;
            reversed = new Cons(row.Data, reversed);
        }

        return SofsValue.Unique(Cons.Items(reversed), type);
    }

    private static SofsValue BuildFunction(SofsCall call)
    {
        bool family = call.Name == Family;
        bool conflict;
        SofsValue result;
        try
        {
            Term type = family ? Term.Tuple(Scalar, Term.List(Scalar)) : Binary;
            if (call.Arity == 2)
            {
                if (call[1] is not Cons { Tail: Nil } list || !Valid(list))
                    throw Invalid();
                type = list.Head;
            }

            bool simple = type is TupleTerm { Items.Count: PairArity } fields && fields.Items[0] is Atom
                && (family ? fields.Items[1] is Cons { Head: Atom, Tail: Nil } : fields.Items[1] is Atom);
            if (simple && family)
                result = SimpleFamily(call[0], type, out conflict);
            else
            {
                result = simple ? SofsValue.Unique(Cons.Items(call[0]), type) : TypedRows(call[0], type);
                if (result.Untyped && result.IsEmpty)
                    return result;
                if (result.Kind is not TupleTerm { Items.Count: PairArity } pair
                    || family && pair.Items[1] is not Cons { Tail: Nil })
                    throw Invalid();
                conflict = !IsFunctional(result.Items);
            }
        }
        catch (ErlangException)
        {
            throw call.Error(family ? call.Arity == 1 ? 530 : 560 : call.Arity == 1 ? 488 : 517);
        }
        if (conflict)
            throw call.Error(family ? call.Arity == 1 ? 527 : 557 : call.Arity == 1 ? 485 : 514, BadFunction);

        return result;
    }

    internal static bool IsFunctional(IEnumerable<Term> tuples)
    {
        Term? previous = null;
        foreach (Term item in tuples)
        {
            if (item is not TupleTerm { Items.Count: PairArity } pair)
                throw Invalid();
            if (previous is not null && previous.NumericEquals(pair.Items[0]))
                return false;
            previous = pair.Items[0];
        }

        return true;
    }

    private static SofsValue SimpleFamily(Term pairs, Term type, out bool conflict)
    {
        conflict = false;
        var result = new List<Term>();
        TupleTerm? previous = null;
        foreach (Term entry in Cons.Items(pairs).OrderBy(static term => term))
        {
            if (entry is not TupleTerm { Items.Count: PairArity } pair)
                throw Invalid();
            Term keys = Unique(Cons.Items(pair.Items[1]));
            if (previous is not null && previous.Items[0].NumericEquals(pair.Items[0]))
            {
                if (!keys.NumericEquals(previous.Items[1]))
                {
                    conflict = true;
                    break;
                }
                continue;
            }

            previous = Term.Tuple(pair.Items[0], keys);
            result.Add(previous);
        }

        return new SofsValue(Cons.From(result), type);
    }
}
