// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2011-2026. All Rights Reserved.
// Copyright (C) 1999-2001 Richard Carlsson
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/gb_sets.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.GbTreeNames;
using static Erlang.GbSetsNames;
using static Erlang.GbSetsFrames;

namespace Erlang;

internal static class GbSetsModule
{
    internal static void Register(ModuleRegistry registry)
        => registry.InstallPreloaded(target =>
        {
            void AddNames(int arity, params string[] functions)
            {
                foreach (string name in functions)
                    target.RegisterReviewedManagedLibrary789(
                        Module,
                        name,
                        arity,
                        (context, arguments) => Invoke(context, name, arguments)
                    );
            }

            AddNames(0, Empty, New);
            AddNames(
                1,
                IsEmpty,
                Size,
                Singleton,
                Balance,
                FromList,
                FromOrdset,
                TakeSmallest,
                Smallest,
                TakeLargest,
                Largest,
                ToList,
                Iterator,
                Next,
                Union,
                Intersection,
                IsSet
            );
            AddNames(
                2,
                IsEqual,
                IsMember,
                IsElement,
                Insert,
                Add,
                AddElement,
                Delete,
                DeleteAny,
                DelElement,
                Smaller,
                Larger,
                Iterator,
                IteratorFrom,
                Union,
                Intersection,
                IsDisjoint,
                Difference,
                Subtract,
                IsSubset,
                Filter,
                Map,
                FilterMap
            );
            AddNames(3, IteratorFrom, Fold);
        });

    internal static async ValueTask<Term> FromElements(ProcessContext context, Term list)
    {
        Term ordered;
        using (OrderCall.Enter(context))
            ordered = await ListSortOperations.Unique(context, list);

        return OrderedSet(ordered);
    }

    internal static TupleTerm OrderedSet(Term ordered)
    {
        int size = Cons.Items(ordered).Count();

        return Term.Tuple(Term.I(size), GbBalance.Known(ordered, size, false));
    }

    internal static ValueTask<Term> Elements(ProcessContext context, Term root)
        => GbRead.List(
            context,
            root,
            false,
            static node => node.Key,
            ListNode,
            ListPending
        );

    internal static bool Member(ProcessContext context, Term key, Term root)
        => GbRead.Find(
            context,
            root,
            key,
            false,
            FindMember
        ) is not null;

    internal static TupleTerm InsertKey(ProcessContext context, Term key, TupleTerm tree)
    {
        if (!GbNode.Nonnegative(tree.Items[0]))
            throw InsertClause.Clause(context, [key, tree]);

        return (TupleTerm)GbMutation.Change(
            context,
            tree,
            key,
            null,
            false,
            GbChange.Insert,
            InsertPath
        );
    }

    private static void CheckArithmetic(ProcessContext context, Term count, CollectionFrame caller)
    {
        if (count is Integer or FloatTerm)
            return;
        using var frame = caller.Enter(context);

        throw RuntimeExceptionCapture.Call(
            context,
            new ErlangException(ErlangErrorReasons.BadArithmetic),
            context.CaptureExecutionChain(),
            ErlangModuleNames.Module,
            ErlangOperators.Minus,
            [count, Term.I(1)],
            true
        );
    }

    private static async ValueTask<Term> Invoke(ProcessContext context, string operation, IReadOnlyList<Term> args)
    {
        using var tail = context.EnterSourceTailCall(Module, operation);
        if (operation is Empty or New)
            return GbNode.EmptyTree;
        Term source = args[^1];

        operation = operation switch
        {
            IsElement => IsMember,
            AddElement => Add,
            DelElement => DeleteAny,
            Subtract => Difference,
            _ => operation
        };
        switch (operation)
        {
            case IsEmpty:
                return CoreModules.Boolean(GbNode.IsEmptyTree(source));

            case IsSet:
                return CoreModules.Boolean(GbNode.IsEmptyTree(source)
                    || source is TupleTerm { Items.Count: HeaderArity } header && GbNode.Nonnegative(header.Items[0])
                    && header.Items[1] is TupleTerm { Items.Count: SetNodeArity });

            case Singleton:
                return Term.Tuple(Term.I(1), Term.Tuple(source, GbNode.End, GbNode.End));

            case FromList:
                return await FromElements(context, source);

            case FromOrdset:
                {
                    int size = GbBalance.Length(context, source, LengthCall);

                    return Term.Tuple(Term.I(size), GbBalance.Checked(
                        context,
                        source,
                        size,
                        false,
                        CheckedPath
                    ));
                }

            case Iterator or IteratorFrom:
                return GbIterator.Start(
                    context,
                    operation,
                    args,
                    false,
                    IteratorPath
                );

            case Next:
                return GbIterator.Advance(
                    context,
                    source,
                    false,
                    IteratorPath
                );

            case Union or Intersection when args.Count == 1:
                return await GbSetsAlgebra.Many(context, operation, source);

            case Union or Intersection or IsEqual or IsDisjoint or Difference or IsSubset:
                return await GbSetsAlgebra.Combine(
                    context,
                    operation,
                    args[0],
                    args[1]
                );

            case Fold or Filter or Map or FilterMap:
                return await GbSetsCallbacks.Apply(context, operation, args);

            case Add or DeleteAny:
                {
                    bool exists;
                    using ((operation == Add ? AddCall : DeleteAnyCall).Enter(context))
                    {
                        if (source is not TupleTerm { Items.Count: HeaderArity } set)
                            throw MemberClause.Clause(context, args);
                        exists = Member(context, args[0], set.Items[1]);
                    }
                    if (exists == (operation == Add))
                        return source;
                    operation = operation == Add ? Insert : Delete;
                    break;
                }
        }

        if (source is not TupleTerm { Items.Count: HeaderArity } tree)
            throw Clause(operation).Clause(context, args);
        Term count = tree.Items[0];
        Term root = tree.Items[1];

        switch (operation)
        {
            case Size:
                return count;

            case Balance:
                {
                    if (!GbNode.Nonnegative(count))
                        throw BalanceClause.Clause(context, args);
                    Term ordered;
                    using (BalancePath.Caller.Enter(context))
                    using (BalanceList.Enter(context))
                        ordered = await Elements(context, root);

                    return Term.Tuple(count, GbBalance.Checked(
                        context,
                        ordered,
                        ((Integer)count).Value,
                        false,
                        BalancePath
                    ));
                }

            case ToList:
                return await Elements(context, root);

            case IsMember:
                return CoreModules.Boolean(Member(context, args[0], root));

            case Smaller or Larger:
                var match = GbRead.Neighbour(
                    context,
                    root,
                    args[0],
                    false,
                    operation == Smaller,
                    operation == Smaller ? FindSmaller : FindLarger,
                    operation == Smaller ? SmallerPending : LargerPending
                );

                return match is { } node ? Term.Tuple(Term.A(Found), node.Key) : Term.A(NoResult);

            case Smallest or Largest:
                return GbRead.Extreme(
                    context,
                    root,
                    false,
                    operation == Smallest,
                    operation == Smallest ? Minimum : Maximum
                ).Key;

            case TakeSmallest or TakeLargest:
                {
                    bool minimum = operation == TakeSmallest;
                    (GbNode entry, Term remaining) result;
                    using ((minimum ? TakeSmallestCall : TakeLargestCall).Enter(context))
                        result = GbMutation.Pop(
                            root,
                            false,
                            minimum,
                            context,
                            minimum ? PopMinimum : PopMaximum,
                            minimum ? MinimumPending : MaximumPending
                        );
                    CheckArithmetic(context, count, minimum ? MinimumSize : MaximumSize);

                    return Term.Tuple(result.entry.Key, Term.Tuple(GbMutation.Decrement(count), result.remaining));
                }

            case Insert:
                return InsertKey(context, args[0], tree);

            default:
                CheckArithmetic(context, count, DeletePath.Caller);

                return GbMutation.Change(
                    context,
                    tree,
                    args[0],
                    null,
                    false,
                    GbChange.Delete,
                    DeletePath
                );
        }
    }

    private static CollectionFrame Clause(string operation) => operation switch
    {
        Size => SizeClause,
        IsMember => MemberClause,
        Insert => InsertClause,
        Balance => BalanceClause,
        Delete => DeleteClause,
        TakeSmallest => TakeSmallestClause,
        TakeLargest => TakeLargestClause,
        Smallest => SmallestClause,
        Largest => LargestClause,
        Smaller => SmallerClause,
        Larger => LargerClause,
        _ => ListClause
    };
}
