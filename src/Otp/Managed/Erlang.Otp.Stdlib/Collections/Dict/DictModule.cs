// SPDX-License-Identifier: Apache-2.0
// Copyright Ericsson AB 2000-2026. All Rights Reserved.
// Modified: C# implementation of OTP-29.2.1 lib/stdlib/src/dict.erl.
// See licenses/OTP-LICENSE.txt and the retained upstream sources.
using static Erlang.DictNames;

namespace Erlang;

internal static class DictModule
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
                ToList,
                FromList,
                Size,
                IsEmpty,
                FetchKeys
            );
            Add(
                2,
                IsKey,
                Fetch,
                Find,
                Erase,
                Take,
                Map,
                Filter
            );
            Add(
                3,
                Store,
                Append,
                AppendList,
                Update,
                UpdateCounter,
                Fold,
                Merge
            );
            Add(4, Update);
        });

    internal static TupleTerm Record(ProcessContext context, Term source, CollectionFrame frame)
        => LinearHash.Is(source, Module) ? (TupleTerm)source
            : throw frame.Error(context, Term.Tuple(Term.A(BadRecord), source));

    private static async ValueTask<Term> Invoke(ProcessContext context, string name, IReadOnlyList<Term> args)
    {
        using var tail = context.EnterSourceTailCall(Module, name);
        if (name == New)
            return LinearHash.Empty(Module);

        Term source = args[^1];
        switch (name)
        {
            case FromList:
                return await CollectionFromList.Fold(
                    context,
                    source,
                    LinearHash.Empty(Module),
                    Insert
                );

            case Size:
                if (!LinearHash.Is(source, Module)
                    || ((TupleTerm)source).Items[LinearHashLayout.Size] is not Integer count || count.Value.Sign < 0)
                    throw DictFrames.SizeClause.Clause(context, args);

                return count;

            case IsEmpty:
                if (!LinearHash.Is(source, Module))
                    throw DictFrames.EmptyClause.Clause(context, args);

                return CoreModules.Boolean(((TupleTerm)source).Items[LinearHashLayout.Size].Equals(Term.I(0)));

            case Fold or FetchKeys or ToList or Merge:
                return await DictTraversal.FoldEntries(context, name, args);

            case Map or Filter:
                return await DictTraversal.Transform(context, name, args);

            case UpdateCounter when args[1] is not (Integer or FloatTerm):
                throw DictFrames.CounterClause.Clause(context, args);

            default:
                return await Access(context, name, args);
        }
    }

    private static Term Insert(ProcessContext context, Term item, Term table)
    {
        if (item is not TupleTerm { Items.Count: 2 } pair)
            throw DictFrames.FromListPair.Clause(context, [item, table]);

        return new DictBucket(
            context,
            DictFrames.StoreSlot,
            table,
            pair.Items[0]
        ).Put(pair.Items[1]);
    }

    private static async ValueTask<Term> Access(ProcessContext context, string name, IReadOnlyList<Term> args)
    {
        var frame = name switch
        {
            IsKey => DictFrames.IsKeySlot,
            Fetch => DictFrames.FetchSlot,
            Find => DictFrames.FindSlot,
            Erase => DictFrames.EraseSlot,
            Take => DictFrames.TakeSlot,
            Store => DictFrames.StoreSlot,
            Append => DictFrames.AppendSlot,
            AppendList => DictFrames.AppendListSlot,
            Update when args.Count == 3 => DictFrames.UpdateSlot,
            Update => DictFrames.UpdateInitialSlot,
            _ => DictFrames.CounterSlot
        };
        var bucket = new DictBucket(
            context,
            frame,
            args[^1],
            args[0]
        );
        switch (name)
        {
            case IsKey:
                return CoreModules.Boolean(bucket.Value is not null);

            case Fetch:
                return bucket.Value ?? throw DictFrames.FetchMissing.Error(context, Term.A(ErlangErrorReasons.BadArgument), args);

            case Find:
                return bucket.Value is null ? Term.A(Missing) : Term.Tuple(Term.A(Success), bucket.Value);

            case Erase:
                return bucket.Remove();

            case Take:
                return bucket.Value is null ? Term.A(Missing) : Term.Tuple(bucket.Value, bucket.Remove());

            case Store:
                return bucket.Put(args[1]);

            case Update:
                return await UpdateValue(context, bucket, args);

            default:
                return await Accumulate(
                    context,
                    bucket,
                    name,
                    args[1]
                );
        }
    }

    private static async ValueTask<Term> Accumulate(
        ProcessContext context,
        DictBucket bucket,
        string name,
        Term argument
    )
    {
        Term value = name == Append ? Term.List(argument) : argument;
        if (bucket.Value is null)
            return bucket.Put(value);

        var (caller, operation) = name switch
        {
            Append => (DictFrames.AppendCall, DictFrames.AppendValue),
            AppendList => (DictFrames.AppendListCall, DictFrames.AppendValues),
            _ => (DictFrames.CounterCall, DictFrames.CounterValue)
        };

        using var call = caller.Enter(context);
        using var update = DictFrames.OnBucket.Enter(context);
        var rest = name switch
        {
            Append => DictFrames.AppendRest,
            AppendList => DictFrames.AppendListRest,
            _ => DictFrames.CounterRest
        };
        using var pending = bucket.HasPrefix ? rest.Enter(context) : null;
        using var inner = operation.Enter(context);
        Term result = await context.Runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            name == UpdateCounter ? Addition : Concatenation,
            bucket.Value,
            value
        );

        return bucket.Put(result);
    }

    private static async ValueTask<Term> UpdateValue(
        ProcessContext context,
        DictBucket bucket,
        IReadOnlyList<Term> args
    )
    {
        bool hasInitial = args.Count == 4;
        if (!hasInitial && bucket.Value is null)
            throw DictFrames.UpdateMissing.Error(context, Term.A(ErlangErrorReasons.BadArgument), args);

        try
        {
            using var caller = (hasInitial ? DictFrames.UpdateInitialCall : DictFrames.UpdateCall).Enter(context);
            using var update = DictFrames.OnBucket.Enter(context);
            var rest = hasInitial ? DictFrames.UpdateInitialRest : DictFrames.UpdateRest;
            using var pending = bucket.HasPrefix ? rest.Enter(context) : null;
            if (bucket.Value is null)
            {
                if (args[1] is not FunctionTerm { Arity: 1 })
                    throw DictFrames.UpdateInitialClause.Clause(context, [args[0], args[1], args[2], Nil.Value]);

                return bucket.Put(args[2]);
            }

            var frame = hasInitial ? DictFrames.UpdateInitialFunction : DictFrames.UpdateFunction;
            Term result = await DictTraversal.Callback(
                context,
                frame,
                args[1],
                [bucket.Value]
            );

            return bucket.Put(result, expand: hasInitial);
        }
        catch (ErlangException error) when (!hasInitial && error.ExceptionClass == ErlangExceptionClasses.Throw
            && error.Reason is Atom { Name: ErlangErrorReasons.BadArgument })
        {
            // OTP update/3 catches throw:badarg from inside on_bucket,
            // including a user callback. update/4 propagates that throw.
            throw DictFrames.UpdateMissing.Error(context, Term.A(ErlangErrorReasons.BadArgument), args);
        }
    }
}
