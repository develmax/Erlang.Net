// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2001-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/sofs.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.SofsNames;

namespace Erlang;

internal static class SofsTypes
{
    internal static Atom Wildcard => Term.A(AnyType);
    internal static Atom Scalar => Term.A(AtomType);
    internal static TupleTerm Binary => Term.Tuple(Scalar, Scalar);

    internal static bool Valid(Term type)
    {
        var work = new Stack<Term>();
        work.Push(type);
        while (work.TryPop(out var next))
        {
            switch (next)
            {
                case Atom { Name: not AnyType }:
                case Cons { Head: Atom { Name: AnyType }, Tail: Nil }:
                    break;
                case Cons { Tail: Nil } list:
                    work.Push(list.Head);
                    break;
                case TupleTerm { Items.Count: > 0 } tuple:
                    foreach (Term field in tuple.Items)
                        work.Push(field);
                    break;
                default:
                    return false;
            }
        }

        return true;
    }

    internal static Term? Unify(Term left, Term right)
    {
        if (left.Equals(right) || right is Atom { Name: AnyType })
            return left;
        if (left is Atom { Name: AnyType })
            return right;
        if (left is Cons { Tail: Nil } a && right is Cons { Tail: Nil } b)
            return Unify(a.Head, b.Head) is { } inner ? Term.List(inner) : null;
        if (left is not TupleTerm x || right is not TupleTerm y || x.Items.Count != y.Items.Count)
            return null;

        Term[] result = new Term[x.Items.Count];
        for (int i = 0; i < result.Length; i++)
        {
            if (Unify(x.Items[i], y.Items[i]) is not { } field)
                return null;
            result[i] = field;
        }

        return new TupleTerm(result);
    }

    internal static bool Match(Term first, Term second) => Unify(first, second) is not null;

    internal static Term Unique(IEnumerable<Term> source)
    {
        var result = new List<Term>();
        foreach (Term item in source.OrderBy(static term => term))
        {
            if (result.Count == 0 || !result[^1].NumericEquals(item))
                result.Add(item);
        }

        return Cons.From(result);
    }

    internal static SofsValue Setify(Term data, Term type)
    {
        if (type is not Cons { Tail: Nil } list)
        {
            var element = Normalize(data, type, type);

            return new SofsValue(element.Data, element.Kind, true);
        }
        if (list.Head is Atom { Name: not AnyType })
            return SofsValue.Unique(Cons.Items(data), list.Head);
        if (list.Head is TupleTerm tuple && NoLists(tuple))
        {
            if (tuple.Items.Count == 0)
                throw Invalid();
            foreach (Term item in Cons.Items(data))
                ValidateShape(item, tuple);

            return SofsValue.Unique(Cons.Items(data), tuple);
        }

        return InferList(data, list.Head, list.Head);
    }

    private static bool NoLists(TupleTerm tuple)
        => tuple.Items.All(static field => field is Atom || field is TupleTerm nested && NoLists(nested));

    private static void ValidateShape(Term data, TupleTerm type)
    {
        if (data is not TupleTerm tuple || tuple.Items.Count != type.Items.Count)
            throw Invalid();
        for (int i = 0; i < type.Items.Count; i++)
        {
            if (type.Items[i] is TupleTerm child)
                ValidateShape(tuple.Items[i], child);
        }
    }

    private static SofsValue InferList(Term data, Term kind, Term original)
    {
        Term reversed = Nil.Value;
        foreach (Term item in Cons.Items(data))
        {
            var current = Normalize(item, kind, original);
            kind = current.Kind;
            reversed = new Cons(current.Data, reversed);
        }

        // create/4 prepends before sorting. For equal numeric keys this
        // selects the last original representative, unlike direct set/1.
        return SofsValue.Unique(Cons.Items(reversed), kind);
    }

    internal static (Term Kind, Term Data) Normalize(Term data, Term kind, Term original)
    {
        bool infer = kind is Atom { Name: AnyType };
        bool fresh = original is Atom { Name: AnyType };
        if (kind is Atom && !infer)
        {
            if (fresh && data is Cons or Nil or TupleTerm)
                throw Invalid();

            return (kind, data);
        }

        if (data is TupleTerm { Items.Count: > 0 } tuple)
        {
            if (!infer && (kind is not TupleTerm fields || fields.Items.Count != tuple.Items.Count))
                throw Invalid();
            var values = new Term[tuple.Items.Count];
            var types = new Term[tuple.Items.Count];
            for (int i = 0; i < tuple.Items.Count; i++)
            {
                Term expected = infer ? Wildcard : ((TupleTerm)kind).Items[i];
                Term seed = infer || fresh ? Wildcard : ((TupleTerm)original).Items[i];
                (types[i], values[i]) = Normalize(tuple.Items[i], expected, seed);
            }

            return (new TupleTerm(types), new TupleTerm(values));
        }
        if (data is Cons or Nil)
        {
            if (!infer && kind is not Cons { Tail: Nil })
                throw Invalid();
            Term expected = infer ? Wildcard : ((Cons)kind).Head;
            Term seed = infer || fresh ? Wildcard : ((Cons)original).Head;
            var nested = InferList(data, expected, seed);

            return (nested.Type, nested.Data);
        }
        if (infer && data is not TupleTerm)
            return (Scalar, data);

        throw Invalid();
    }

    internal static ErlangException Invalid() => new(ErlangErrorReasons.BadArgument);
}
