// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2011-2026. All Rights Reserved.
// Copyright (C) 1999-2001 Sven-Olof Nyström, Richard Carlsson
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/gb_trees.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.GbTreeNames;
using static Erlang.GbTreesNames;
using static Erlang.GbTreesFrames;

namespace Erlang;

internal static class GbTreesModule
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

            Add(0, Empty);
            Add(
                1,
                IsEmpty,
                Size,
                Balance,
                FromList,
                FromOrddict,
                TakeSmallest,
                TakeLargest,
                Smallest,
                Largest,
                ToList,
                Keys,
                Values,
                Iterator,
                Next
            );
            Add(
                2,
                Lookup,
                IsDefined,
                Get,
                DeleteAny,
                Delete,
                TakeAny,
                Take,
                Smaller,
                Larger,
                Iterator,
                IteratorFrom,
                Map
            );
            Add(
                3,
                Insert,
                Update,
                Enter,
                IteratorFrom
            );
        });

    private static async ValueTask<Term> Invoke(ProcessContext context, string operation, IReadOnlyList<Term> args)
    {
        using var tail = context.EnterSourceTailCall(Module, operation);
        if (operation == Empty)
            return GbNode.EmptyTree;

        Term source = args[^1];
        switch (operation)
        {
            case IsEmpty:
                return CoreModules.Boolean(GbNode.IsEmptyTree(source));

            case FromList:
                return await FromPairs(context, source);

            case FromOrddict:
                {
                    int size = GbBalance.Length(context, source, LengthCall);

                    return Term.Tuple(Term.I(size), GbBalance.Checked(
                        context,
                        source,
                        size,
                        true,
                        CheckedPath
                    ));
                }

            case Iterator or IteratorFrom:
                return GbIterator.Start(
                    context,
                    operation,
                    args,
                    true,
                    IteratorPath
                );

            case Next:
                return GbIterator.Advance(
                    context,
                    source,
                    true,
                    IteratorPath
                );

            case DeleteAny or TakeAny or Enter:
                {
                    Term key = args[0];
                    var frame = operation == TakeAny ? TakeAnyCall : operation == DeleteAny ? DeleteAnyCall : EnterCall;
                    bool found;
                    using (frame.Enter(context))
                    {
                        if (source is not TupleTerm { Items.Count: HeaderArity } item)
                            throw DefinedClause.Clause(context, [key, source]);
                        found = GbRead.Find(
                            context,
                            item.Items[1],
                            key,
                            true,
                            FindDefined
                        ) is not null;
                    }
                    if (operation != Enter && !found)
                        return operation == TakeAny ? Term.A(Missing) : source;
                    operation = operation == Enter ? found ? Update : Insert : operation == TakeAny ? Take : Delete;
                    break;
                }
        }

        if (source is not TupleTerm { Items.Count: HeaderArity } tree)
            throw Clause(operation).Clause(context, args);
        Term count = tree.Items[0];
        Term root = tree.Items[1];
        if ((operation is Size or Delete or Take or Balance or TakeSmallest or TakeLargest && !GbNode.Nonnegative(count))
            || operation == Insert && count is not Integer)
            throw Clause(operation).Clause(context, args);

        switch (operation)
        {
            case Size:
                return count;

            case Balance:
                {
                    Term ordered;
                    using (BalancePath.Caller.Enter(context))
                    using (BalanceList.Enter(context))
                        ordered = await GbRead.List(
                            context,
                            root,
                            true,
                            static node => node.Entry,
                            ListNode,
                            ListPending
                        );

                    return Term.Tuple(count, GbBalance.Checked(
                        context,
                        ordered,
                        ((Integer)count).Value,
                        true,
                        BalancePath
                    ));
                }

            case Keys:
                return await GbRead.List(
                    context,
                    root,
                    true,
                    static node => node.Key,
                    KeysNode,
                    KeysPending
                );

            case Values:
                return await GbRead.List(
                    context,
                    root,
                    true,
                    static node => node.Value!,
                    ValuesNode,
                    ValuesPending
                );

            case ToList:
                return await GbRead.List(
                    context,
                    root,
                    true,
                    static node => node.Entry,
                    ListNode,
                    ListPending
                );

            case Lookup:
                return GbRead.Find(
                    context,
                    root,
                    args[0],
                    true,
                    FindLookup
                ) is { } node
                    ? Term.Tuple(Term.A(LookupValue), node.Value!) : Term.A(NoResult);

            case IsDefined:
                return CoreModules.Boolean(GbRead.Find(
                    context,
                    root,
                    args[0],
                    true,
                    FindDefined
                ) is not null);

            case Get:
                return GbRead.Find(
                    context,
                    root,
                    args[0],
                    true,
                    FindGet,
                    required: true
                )!.Value.Value!;

            case Smaller or Larger:
                return GbRead.Neighbour(
                    context,
                    root,
                    args[0],
                    true,
                    operation == Smaller,
                    operation == Smaller ? FindSmaller : FindLarger,
                    operation == Smaller ? SmallerPending : LargerPending
                )?.Entry ?? Term.A(NoResult);

            case Smallest or Largest:
                return GbRead.Extreme(
                    context,
                    root,
                    true,
                    operation == Smallest,
                    operation == Smallest ? Minimum : Maximum
                ).Entry;

            case TakeSmallest or TakeLargest:
                {
                    bool minimum = operation == TakeSmallest;
                    using var caller = (minimum ? TakeSmallestCall : TakeLargestCall).Enter(context);
                    var (entry, remaining) = GbMutation.Pop(
                        root,
                        true,
                        minimum,
                        context,
                        minimum ? PopMinimum : PopMaximum,
                        minimum ? MinimumPending : MaximumPending
                    );

                    return Term.Tuple(entry.Key, entry.Value!, Term.Tuple(GbMutation.Decrement(count), remaining));
                }

            case Map:
                if (args[0] is not FunctionTerm { Arity: 2 } callback)
                    throw MapClause.Clause(context, args);

                return Term.Tuple(count, await GbTreesMap.Transform(context, callback, root));

            default:
                var (change, path) = operation switch
                {
                    Insert => (GbChange.Insert, InsertPath),
                    Update => (GbChange.Update, UpdatePath),
                    Take => (GbChange.Take, TakePath),
                    _ => (GbChange.Delete, DeletePath)
                };

                return GbMutation.Change(
                    context,
                    tree,
                    args[0],
                    args.Count == 3 ? args[1] : null,
                    true,
                    change,
                    path
                );
        }
    }

    private static CollectionFrame Clause(string operation) => operation switch
    {
        Size => SizeClause,
        Lookup => LookupClause,
        IsDefined => DefinedClause,
        Get => GetClause,
        Update => UpdateClause,
        Insert => InsertClause,
        Balance => BalanceClause,
        Delete => DeleteClause,
        Take => TakeClause,
        TakeSmallest => TakeSmallestClause,
        TakeLargest => TakeLargestClause,
        Smallest => SmallestClause,
        Largest => LargestClause,
        Smaller => SmallerClause,
        Larger => LargerClause,
        ToList => ListClause,
        Keys => KeysClause,
        Values => ValuesClause,
        _ => MapClause
    };

    private static async ValueTask<Term> FromPairs(ProcessContext context, Term list)
    {
        // OTP orddict:from_list/1 reverses before a stable unique key sort.
        // The last numeric-equal key supplies both its representation and value.
        Term reversed = Nil.Value;
        while (list is Cons { Head: TupleTerm { Items.Count: PairArity } } cell)
        {
            await context.ReduceAsync();
            reversed = new Cons(cell.Head, reversed);
            list = cell.Tail;
        }
        if (list is not Nil)
        {
            using var caller = OrderCall.Enter(context);
            using var pairs = PairsCall.Enter(context);

            throw ReversePairs.Clause(context, [list, reversed]);
        }

        Term ordered = ListSortOperations.Sort(reversed, unique: true, position: Term.I(1));
        int size = Cons.Items(ordered).Count();

        return Term.Tuple(Term.I(size), GbBalance.Known(ordered, size, true));
    }
}
