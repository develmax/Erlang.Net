// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2001-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/sofs.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.SofsNames;
using static Erlang.SofsTypes;
using static Erlang.SofsRows;

namespace Erlang;

internal static class SofsCallbacks
{
    internal static ValueTask<Term> Invoke(
        ProcessContext context,
        CollectionFrame site,
        Term function,
        Term argument
    )
    {
        if (function is FunctionTerm { Arity: 1 })
            return site.Invoke(context, function, [argument]);

        // A rejected non-tail call includes both the failing instruction
        // and its return continuation at the same source position.
        using var continuation = site.Enter(context);
        Term reason = function is FunctionTerm
            ? Term.Tuple(Term.A(ErlangErrorReasons.BadArity), Term.Tuple(function, Term.List(argument)))
            : Term.Tuple(Term.A(ErlangErrorReasons.BadFunction), function);

        throw site.Error(context, reason);
    }

    internal static Term? ExternalFunction(Term function)
        => function is TupleTerm { Items.Count: PairArity } pair && pair.Items[0] is Atom { Name: External }
            && pair.Items[1] is not Atom ? pair.Items[1] : null;

    private static Term ElementType(Term kind) => kind is Cons { Tail: Nil } list ? list.Head : kind;

    private static Term Wrap(Term data, Term element) => new SofsValue(data, element, data is not (Nil or Cons)).Export();

    internal static async ValueTask<Term> Filter(SofsCall call)
    {
        var source = call.Read(1);
        bool family = call.Name == FamilySpecification;
        if (family && source.Untyped)
            return call[1];

        Term kind = family ? SofsFamilies.FamilyType(call, source, 2483).Member : ElementType(source.Kind);
        var selected = new List<Term>();
        Term? external = ExternalFunction(call[0]);
        var caller = (family, external is not null) switch
        {
            (false, false) => (726, new CollectionFrame(
                Module,
                FilterHelper,
                4,
                3237
            )),
            (false, true) => (728, new CollectionFrame(
                Module,
                Specification,
                3,
                3249
            )),
            (true, false) => (2472, new CollectionFrame(
                Module,
                FilterFamilyHelper,
                4,
                3965
            )),
            (true, true) => (2474, new CollectionFrame(
                Module,
                FilterExternalFamilyHelper,
                3,
                3977
            ))
        };

        foreach (Term item in source.Items)
        {
            await call.Context.ReduceAsync();
            Term data = family ? Pair(item).Y : item;
            Term argument = external is not null ? data : family ? new SofsValue(data, kind).Export() : Wrap(data, kind);
            Term answer;
            using (call.At(caller.Item1).Enter(call.Context))
                answer = await Invoke(
                    call.Context,
                    caller.Item2,
                    external ?? call[0],
                    argument
                );
            if (answer is Atom { Name: ErlangBooleanAtoms.True })
                selected.Add(item);
            else if (answer is not Atom { Name: ErlangBooleanAtoms.False })
                throw call.Error(family ? 2480 : 734);
        }

        return new SofsValue(Cons.From(selected), source.Kind).Export();
    }

    internal static async ValueTask<Term> FamilyMap(SofsCall call)
    {
        var family = call.Read(1);
        if (family.Untyped)
            return call[1];

        var (domain, member) = SofsFamilies.FamilyType(call, family, 2863);
        if (family.IsEmpty)
            return SofsValue.Empty.Export();
        if (ExternalFunction(call[0]) is not null)
            throw call.Error(2860);
        var (data, type) = await Substitute(
            call,
            family,
            member,
            2853,
            2857,
            true
        );

        return new SofsValue(data, Term.Tuple(domain, type)).Export();
    }

    internal static ValueTask<(Term Data, Term Type)> Map(SofsCall call, SofsValue source)
    {
        int error = call.Name switch
        {
            Restriction => 1908,
            Drestriction => 1994,
            Substitution => 2157,
            Partition => 2302,
            _ => 2809
        };

        // OTP inlines subst/3 into the public caller.
        return Substitute(
            call,
            source,
            ElementType(source.Kind),
            3808,
            error,
            false
        );
    }

    private static async ValueTask<(Term Data, Term Type)> Substitute(
        SofsCall call,
        SofsValue source,
        Term member,
        int caller,
        int error,
        bool family
    )
    {
        var inner = family ? new CollectionFrame(
            Module,
            ProjectFamilyHelper,
            5,
            4100
        ) : new CollectionFrame(
            Module,
            SubstitutionHelper,
            5,
            3811
        );
        var setfun = new CollectionFrame(
            Module,
            SetFunctionHelper,
            4,
            4108
        );
        var items = new List<Term>();
        Term type = Wildcard;
        foreach (Term row in source.Items)
        {
            await call.Context.ReduceAsync();
            var (key, data) = family ? Pair(row) : (row, row);
            Term answer;
            using (call.At(caller).Enter(call.Context))
            using (inner.Enter(call.Context))
                answer = await Invoke(
                    call.Context,
                    setfun,
                    call[0],
                    Wrap(data, member)
                );

            if (!SofsValue.TryRead(answer, out var set))
                throw call.Error(error);
            Term next = Unify(type, set.Type) ?? throw call.Mismatch(error);
            if (set.Ordered && !set.Type.Equals(next))
            {
                using var frame = call.At(caller).Enter(call.Context);
                using var nested = inner.Enter(call.Context);

                throw new CollectionFrame(
                    Module,
                    SetFunctionHelper,
                    4,
                    4116
                ).Case(call.Context, next);
            }

            type = next;
            items.Add(Term.Tuple(key, set.Data));
        }

        return (Cons.From(items), type);
    }
}
