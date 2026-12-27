// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2000-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/sets.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.SetsNames;

namespace Erlang;

internal static class SetsModule
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(target =>
        {
            void Add(int arity, params string[] functions)
            {
                foreach (string name in functions)
                    target.RegisterReviewedManagedLibrary789(
                        Module,
                        name,
                        arity,
                        (context, arguments) => Invoke(context, name, arguments)
                    );
            }

            Add(0, New);
            Add(
                1,
                New,
                IsSet,
                Size,
                IsEmpty,
                ToList,
                FromList,
                Union,
                Intersection
            );
            Add(
                2,
                FromList,
                IsElement,
                AddElement,
                DelElement,
                Union,
                Intersection,
                IsEqual,
                IsDisjoint,
                Subtract,
                IsSubset,
                Filter,
                Map,
                FilterMap
            );
            Add(3, Fold);
        });

    private static async ValueTask<Term> Invoke(ProcessContext context, string name, IReadOnlyList<Term> args)
    {
        using var tail = context.EnterSourceTailCall(Module, name);
        Term set = args.Count == 0 ? Nil.Value : args[^1];
        switch (name)
        {
            case New:
                return args.Count > 0 && await UseLinearVersion(context, set, SetsFrames.NewOption)
                    ? LinearHash.Empty(Record) : new MapTerm([]);

            case FromList:
                if (args.Count == 2 && await UseLinearVersion(context, set, SetsFrames.FromListOption))
                    return await CollectionFromList.Fold(
                        context,
                        args[0],
                        LinearHash.Empty(Record),
                        Add
                    );

                return await FromKeys(context, args[0]);

            case IsSet:
                return CoreModules.Boolean(IsRepresentation(set));

            case Size:
                return Count(context, set);

            case IsEmpty:
                if (!IsRepresentation(set))
                    throw SetsFrames.EmptyClause.Clause(context, args);

                return CoreModules.Boolean(Count(context, set).Equals(Term.I(0)));

            case ToList:
                return await AsList(context, set);

            case IsElement:
                return CoreModules.Boolean(Contains(context, args[0], set));

            case AddElement:
                return Add(context, args[0], set);

            case DelElement:
                return Delete(context, args[0], set);

            case Union or Intersection when args.Count == 1:
                return await SetsAlgebra.Many(context, name, set);

            case Fold or Filter or Map or FilterMap:
                return await SetsCallbacks.Apply(context, name, args);

            default:
                return await SetsAlgebra.Combine(
                    context,
                    name,
                    args[0],
                    set
                );
        }
    }

    internal static bool IsRepresentation(Term set) => set is MapTerm || LinearHash.Is(set, Record);

    private static async ValueTask<bool> UseLinearVersion(ProcessContext context, Term options, CollectionFrame caller)
    {
        Term version;
        using (caller.Enter(context))
            version = await ProplistValueLookup.ReadAsync(
                context,
                Term.A(SetsNames.Version),
                options,
                Term.I(MapVersion)
            );

        if (version.Equals(Term.I(LinearVersion)))
            return true;
        if (version.Equals(Term.I(MapVersion)))
            return false;

        throw caller.Case(context, version);
    }

    internal static Term Count(ProcessContext context, Term set)
    {
        if (set is MapTerm map)
            return Term.I(map.Entries.Count);
        if (LinearHash.Is(set, Record))
            return ((TupleTerm)set).Items[LinearHashLayout.Size];

        throw SetsFrames.SizeClause.Clause(context, [set]);
    }

    internal static MapTerm Canonical(ProcessContext context, IEnumerable<Term> keys)
        => MapOperations.FromList(Cons.From(keys.Select(key => Term.Tuple(key, Nil.Value))), context.Runtime);

    internal static async ValueTask<MapTerm> FromKeys(ProcessContext context, Term list)
    {
        Term rest = list;
        var keys = new List<Term>();
        while (rest is Cons cell)
        {
            await context.ReduceAsync();
            keys.Add(cell.Head);
            rest = cell.Tail;
        }
        if (rest is not Nil)
        {
            using var frame = SetsFrames.MapFromKeys.Enter(context);

            throw RuntimeExceptionCapture.Call(
                context,
                new ErlangException(ErlangErrorReasons.BadArgument),
                context.CaptureExecutionChain(),
                MapModuleNames.Module,
                MapModuleNames.FromKeys,
                [list, Nil.Value],
                true
            );
        }

        return Canonical(context, keys);
    }

    internal static IEnumerable<Term> Elements(ProcessContext context, Term set)
    {
        if (set is MapTerm map)
        {
            foreach (var entry in MapIteration.Entries(map, context.Runtime))
                yield return entry.Key;
        }
        else
        {
            foreach (Term bucket in LinearHash.FoldBuckets((TupleTerm)set))
            {
                Term rest = bucket;
                while (rest is Cons cell)
                {
                    yield return cell.Head;
                    rest = cell.Tail;
                }
                if (rest is not Nil)
                    throw new ErlangException(ErlangErrorReasons.FunctionClause);
            }
        }
    }

    internal static async ValueTask<Term> AsList(ProcessContext context, Term set)
    {
        if (!IsRepresentation(set))
            throw SetsFrames.ListClause.Clause(context, [set]);
        if (set is MapTerm)
            return Cons.From(Elements(context, set));

        Term result = Nil.Value;
        foreach (Term item in Elements(context, set))
        {
            await context.ReduceAsync();
            result = new Cons(item, result);
        }

        return result;
    }

    internal static bool Contains(ProcessContext context, Term item, Term set)
    {
        if (set is MapTerm map)
            return map.TryGet(item, out _);
        if (!LinearHash.Is(set, Record))
            throw SetsFrames.MemberClause.Clause(context, [item, set]);

        var table = (TupleTerm)set;
        int slot = LinearHash.Slot(table, item);

        return Cons.Items(LinearHash.Bucket(table, slot)).Contains(item);
    }

    internal static Term Add(ProcessContext context, Term item, Term set)
    {
        if (set is MapTerm map)
            return MapOperations.Put(
                item,
                Nil.Value,
                map,
                runtime: context.Runtime
            );
        if (!LinearHash.Is(set, Record))
            throw SetsFrames.AddClause.Clause(context, [item, set]);

        var table = (TupleTerm)set;
        int slot = LinearHash.Slot(table, item);
        Term bucket = LinearHash.Bucket(table, slot);
        if (Cons.Items(bucket).Contains(item))
            return set;

        var updated = LinearHash.PutBucket(table, slot, new Cons(item, bucket));

        return LinearHash.Expand(updated, 1, static element => element);
    }

    private static Term Delete(ProcessContext context, Term item, Term set)
    {
        if (set is MapTerm map)
            return MapOperations.Remove(item, map);
        if (!LinearHash.Is(set, Record))
            throw SetsFrames.DeleteClause.Clause(context, [item, set]);

        var table = (TupleTerm)set;
        int slot = LinearHash.Slot(table, item);
        Term bucket = LinearHash.Bucket(table, slot);
        var prefix = new List<Term>();
        while (bucket is Cons cell)
        {
            if (item.Equals(cell.Head))
                return LinearHash.Contract(LinearHash.PutBucket(table, slot, Cons.From(prefix, cell.Tail)), 1);
            prefix.Add(cell.Head);
            bucket = cell.Tail;
        }
        if (bucket is not Nil)
            throw new ErlangException(ErlangErrorReasons.BadArgument);

        return set;
    }
}
