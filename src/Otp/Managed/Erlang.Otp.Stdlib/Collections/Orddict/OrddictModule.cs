// Managed implementation of OTP 29.2.1 lib/stdlib/src/orddict.erl.
// Copyright Ericsson AB. See licenses/OTP-LICENSE.txt and the retained source.
using static Erlang.OrddictNames;

namespace Erlang;

internal static class OrddictModule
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

    private static ErlangException Clause() => new(ErlangErrorReasons.FunctionClause);

    private static TupleTerm Entry(Cons cell) => cell.Head is TupleTerm { Items.Count: 2 } pair ? pair : throw Clause();

    private static async ValueTask<Term> Invoke(ProcessContext context, string name, IReadOnlyList<Term> args)
    {
        if (name == New)
            return Nil.Value;
        Term list = args[^1];
        switch (name)
        {
            case ToList:
                return list;
            case IsEmpty:
                return list switch
                {
                    Nil => CoreModules.Boolean(true),
                    Cons => CoreModules.Boolean(false),
                    _ => throw Clause()
                };
            case Size:
                return await context.Runtime.Modules.Call(
                    context,
                    ErlangModuleNames.Module,
                    ErlangModuleNames.Length,
                    list
                );
            case FromList:
                {
                    Term reversed = Nil.Value;
                    while (list is Cons cell)
                    {
                        await context.ReduceAsync();
                        reversed = new Cons(Entry(cell), reversed);
                        list = cell.Tail;
                    }
                    if (list is not Nil)
                        throw Clause();

                    return await context.Runtime.Modules.Call(
                        context,
                        ListModuleNames.Module,
                        ListModuleNames.UniqueKeySort,
                        Term.I(1),
                        reversed
                    );
                }
            case Merge:
                return await MergeLists(context, args);
            case Fold or Map or Filter or FetchKeys:
                return await Traverse(context, name, args);
            default:
                return await Search(context, name, args);
        }
    }

    private static async ValueTask<Term> Search(ProcessContext context, string name, IReadOnlyList<Term> args)
    {
        var prefix = new List<Term>();
        Term key = args[0];
        Term rest = args[^1];
        Term? old = null;
        while (rest is Cons cell)
        {
            await context.ReduceAsync();
            var pair = Entry(cell);
            int order = TermOrder.Compare(key, pair.Items[0]);
            if (order < 0)
                break;
            rest = cell.Tail;
            if (order == 0)
            {
                old = pair.Items[1];
                break;
            }
            if (name is not (IsKey or Fetch or Find))
                prefix.Add(pair);
        }
        if (old is null && rest is not (Cons or Nil))
            throw Clause();

        switch (name)
        {
            case IsKey:
                return CoreModules.Boolean(old is not null);
            case Fetch:
                return old ?? throw Clause();
            case Find:
                return old is null ? Term.A(Missing) : Term.Tuple(Term.A(Success), old);
            case Take:
                return old is null ? Term.A(Missing) : Term.Tuple(old, Cons.From(prefix, rest));
            case Erase:
                return Cons.From(prefix, rest);
        }

        Term value = args[1];
        switch (name)
        {
            case Append or AppendList:
                if (name == Append)
                    value = Term.List(value);
                if (old is not null)
                    value = Cons.From(Cons.Items(old), value);
                break;
            case Update:
                if (old is null)
                    value = args.Count == 4 ? args[2] : throw Clause();
                else
                    value = await ListCallback.Invoke(context, value, [old]);
                break;
            case UpdateCounter when old is not null:
                value = await context.Runtime.Modules.Call(
                    context,
                    ErlangModuleNames.Module,
                    Addition,
                    old,
                    value
                );
                break;
        }
        prefix.Add(Term.Tuple(key, value));

        return Cons.From(prefix, rest);
    }

    private static async ValueTask<Term> Traverse(ProcessContext context, string name, IReadOnlyList<Term> args)
    {
        var result = new List<Term>();
        Term rest = args[^1];
        Term accumulator = name == Fold ? args[1] : Nil.Value;
        while (rest is Cons cell)
        {
            await context.ReduceAsync();
            var pair = Entry(cell);
            Term key = pair.Items[0];
            Term value = pair.Items[1];
            switch (name)
            {
                case FetchKeys:
                    result.Add(key);
                    break;
                case Fold:
                    accumulator = await ListCallback.Invoke(context, args[0], [key, value, accumulator]);
                    break;
                case Map:
                    result.Add(Term.Tuple(key, await ListCallback.Invoke(context, args[0], [key, value])));
                    break;
                case Filter:
                    if (await ListCallback.Compare(
                        context,
                        args[0],
                        key,
                        value
                    ))
                        result.Add(pair);
                    break;
            }
            rest = cell.Tail;
        }
        if (rest is not Nil || name != FetchKeys && (args[0] is not FunctionTerm fun || fun.Arity != (name == Fold ? 3 : 2)))
            throw Clause();

        return name == Fold ? accumulator : Cons.From(result);
    }

    private static async ValueTask<Term> MergeLists(ProcessContext context, IReadOnlyList<Term> args)
    {
        var prefix = new List<Term>();
        Term left = args[1];
        Term right = args[2];
        while (left is Cons first && right is Cons second)
        {
            await context.ReduceAsync();
            var a = Entry(first);
            var b = Entry(second);
            Term key = a.Items[0];
            int order = TermOrder.Compare(key, b.Items[0]);
            if (order == 0)
            {
                var value = await ListCallback.Invoke(context, args[0], [key, a.Items[1], b.Items[1]]);
                prefix.Add(Term.Tuple(key, value));
            }
            else
                prefix.Add(order < 0 ? a : b);
            if (order <= 0)
                left = first.Tail;
            if (order >= 0)
                right = second.Tail;
        }
        if (args[0] is not FunctionTerm { Arity: 3 } || left is not Nil && right is not Nil)
            throw Clause();

        return Cons.From(prefix, left is Nil ? right : left);
    }
}
