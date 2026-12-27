// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2001-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/sofs.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.SofsNames;
using static Erlang.SofsTypes;
using static Erlang.SofsRows;

namespace Erlang;

internal static class SofsProjection
{
    internal static async ValueTask<Term> Apply(SofsCall call)
    {
        if (call.Name == Partition && call.Arity == 1)
            return ByMembership(call);
        if (call.Name is Restriction or Drestriction && call.Arity == 2)
            call = call with { Args = [Term.I(1), call[0], call[1]] };

        if (call.Arity == 2 && call.Name is Projection or Partition
            && !(call[0] is Integer && SofsValue.TryRead(call[1], out var set) && !set.Ordered))
        {
            Term relation;
            using (call.At(call.Name == Projection ? 2059 : 2229).Enter(call.Context))
                relation = await Apply(call with { Name = call.Name == Projection ? Substitution : PartitionFamily });

            return SofsRelations.Apply(call with { Name = RelationRange, Args = [relation] });
        }

        var source = call.Read(1);
        SofsValue? keys = call.Arity == 3 ? call.Read(2) : null;
        if (call[0] is Integer index)
            return ByIndex(
                call,
                source,
                keys,
                index
            );

        Term? function = SofsCallbacks.ExternalFunction(call[0]);

        return function is null ? await BySet(call, source, keys) : await ByExternal(
            call,
            source,
            keys,
            function
        );
    }

    private static Term ByMembership(SofsCall call)
    {
        Term canonical;
        Term members;
        Term groups;
        using (call.At(2194).Enter(call.Context))
        {
            canonical = SofsBasic.Apply(call with { Name = CanonicalRelation });
            members = SofsRelations.Apply(call with { Name = RelationToFamily, Args = [canonical] });
        }
        using (call.At(2195).Enter(call.Context))
        {
            Term inverse = SofsRelations.Apply(call with { Name = Converse, Args = [members] });
            groups = SofsRelations.Apply(call with { Name = RelationToFamily, Args = [inverse] });
        }

        return SofsRelations.Apply(call with { Name = RelationRange, Args = [groups] });
    }

    private static Term ByIndex(
        SofsCall call,
        SofsValue source,
        SofsValue? keys,
        Integer index
    )
    {
        if (source.Untyped)
            return call.Arity == 3 && call.Name == Partition ? Term.Tuple(call[1], call[1]) : call[1];
        if (source.Kind is not TupleTerm kind || index.Value < 1 || index.Value > kind.Items.Count)
            throw call.Error(call.Name switch
            {
                Restriction => 1874,
                Drestriction => 1959,
                Projection => 2052,
                Substitution => 2142,
                PartitionFamily => 2791,
                _ => keys.HasValue ? 2265 : 2222
            });

        int i = (int)index.Value - 1;
        Term type = kind.Items[i];
        if (keys is { } values)
        {
            if (!Match(type, values.Kind))
                throw call.Mismatch(call.Name switch
                {
                    Restriction => 1887,
                    Drestriction => 1972,
                    _ => 2280
                });

            return Select(
                call,
                source,
                values,
                Indexed(source.Data, i),
                i != 0
            );
        }
        if (call.Name == Projection)
        {
            var terms = source.Items.Select(row => FieldAt(row, i));

            return SofsValue.Unique(i == 0 ? terms : terms.Reverse(), type).Export();
        }
        if (call.Name == Substitution)
        {
            var data = source.Items.Select(row => Term.Tuple(row, FieldAt(row, i)));

            return new SofsValue(Cons.From(data), Term.Tuple(kind, type)).Export();
        }

        Term grouped = Group(Indexed(source.Data, i));
        if (call.Name == PartitionFamily)
            return new SofsValue(grouped, Term.Tuple(type, source.Type)).Export();

        var blocks = Rows(grouped).Select(static row => row.Y);

        return new SofsValue(Cons.From(i == 0 ? blocks : blocks.OrderBy(static block => block)), source.Type).Export();
    }

    private static async ValueTask<Term> BySet(SofsCall call, SofsValue source, SofsValue? keys)
    {
        if (keys is { Untyped: true })
            return call.Name switch
            {
                Restriction => call[2],
                Drestriction => call[1],
                _ => Term.Tuple(call[2], call[1])
            };
        if (!keys.HasValue && source.IsEmpty)
            return SofsValue.Empty.Export();

        var (data, type) = await SofsCallbacks.Map(call, source);
        if (call.Name == Substitution)
            return new SofsValue(data, Term.Tuple(source.Kind, type)).Export();
        Term rows = Transpose(data);
        if (keys is not { } values)
            return new SofsValue(Group(rows), Term.Tuple(type, source.Type)).Export();
        if (!Match(type, values.Kind))
            throw call.Mismatch(call.Name switch
            {
                Restriction => 1905,
                Drestriction => 1991,
                _ => 2299
            });

        return Select(
            call,
            source,
            values,
            rows,
            true
        );
    }

    private static async ValueTask<Term> ByExternal(
        SofsCall call,
        SofsValue source,
        SofsValue? keys,
        Term function
    )
    {
        if (source.Untyped)
            return call.Name == Partition ? Term.Tuple(call[1], call[1]) : SofsValue.Empty.Export();

        var (type, sort) = await SofsExternal.Check(call, source.Kind, function);
        if (keys.HasValue && !Match(type, keys.Value.Kind))
            throw call.Mismatch(call.Name switch
            {
                Restriction => 1923,
                Drestriction => 2010,
                _ => 2318
            });

        Term rows = await SofsExternal.Map(
            call,
            source,
            function,
            sort
        );
        if (call.Name == Substitution)
            return new SofsValue(rows, Term.Tuple(source.Kind, type)).Export();
        if (keys is null)
            return new SofsValue(Group(rows), Term.Tuple(type, source.Type)).Export();

        return Select(
            call,
            source,
            keys.Value,
            rows,
            sort || call.Name == Partition
        );
    }

    private static Term Select(
        SofsCall call,
        SofsValue source,
        SofsValue keys,
        Term rows,
        bool sort
    )
    {
        var yes = new List<Term>();
        var no = new List<Term>();
        foreach (var (value, included) in Mark(keys.Data, rows))
            (included ? yes : no).Add(value);

        Term Result(List<Term> terms)
            => new SofsValue(Cons.From(sort ? terms.OrderBy(static item => item) : terms), source.Kind).Export();

        return call.Name switch
        {
            Restriction => Result(yes),
            Drestriction => Result(no),
            _ => Term.Tuple(Result(yes), Result(no))
        };
    }
}
