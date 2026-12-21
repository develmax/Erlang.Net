using Erlang;
namespace Erlang.Tests;

internal static class EtsTraversalHostChecks
{
    internal static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(EtsTraversalHostNames.Failure);
    }

    internal static void Register(ProcessRuntime runtime)
    {
        RuntimeNativePrimitiveProviders.Register(runtime, runtime.Modules, RuntimeNativePrimitives.EtsStorageCore);
        RuntimeBootstrapEtsTraversal416.Register(runtime, runtime.Modules);
    }

    internal static async Task Ordered()
    {
        await using var runtime = new ProcessRuntime();
        Register(runtime);
        RuntimeBootstrapEtsTraversal416.Register(runtime, runtime.Modules);
        Require(runtime.NativePrimitives.Bindings.Count == 11);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async c =>
        {
            async Task<Term> Call(string f, params Term[] args) => await runtime.Modules.Call(
                c,
                EtsTraversalHostNames.Ets,
                f,
                args
            );
            Term table = await Call(
                EtsTraversalHostNames.New,
                Term.A(EtsTraversalHostNames.Table),
                Term.List(Term.A(EtsTraversalHostNames.Ordered))
            );
            Term low = new FloatTerm(1.0), middle = Term.I(2), high = Term.I(3);
            Term row1 = Term.Tuple(low, Term.I(10)), row2 = Term.Tuple(middle, Term.I(20)), row3 = Term.Tuple(high, Term.I(30));
            try
            {
                _ = await Call(EtsTraversalHostNames.Insert, table, Term.List(row3, row1, row2));
                Require((await Call(EtsTraversalHostNames.First, table)).Equals(low));
                Require((await Call(EtsTraversalHostNames.Last, table)).Equals(high));
                Require((await Call(EtsTraversalHostNames.Next, table, Term.I(1))).Equals(middle));
                Require((await Call(EtsTraversalHostNames.Previous, table, new FloatTerm(2.0))).Equals(low));
                Require((await Call(EtsTraversalHostNames.FirstLookup, table)).Equals(Term.Tuple(low, Term.List(row1))));
                Require((await Call(EtsTraversalHostNames.LastLookup, table)).Equals(Term.Tuple(high, Term.List(row3))));
                Require((await Call(EtsTraversalHostNames.NextLookup, table, new FloatTerm(1.5))).Equals(Term.Tuple(middle, Term.List(row2))));
                Require((await Call(EtsTraversalHostNames.PreviousLookup, table, new FloatTerm(2.5))).Equals(Term.Tuple(middle, Term.List(row2))));
                Require((await Call(EtsTraversalHostNames.Next, table, high)).Equals(Term.A(EtsTraversalHostNames.End)));
                foreach (string f in new[] { EtsTraversalHostNames.Next, EtsTraversalHostNames.Previous, EtsTraversalHostNames.NextLookup, EtsTraversalHostNames.PreviousLookup })
                    await EtsSelectAccess.BadArgument(() => runtime.Modules.Call(
                        c,
                        EtsTraversalHostNames.Ets,
                        f,
                        table,
                        Term.A(EtsTraversalHostNames.End)
                    ));
            }
            finally
            {
                _ = await Call(EtsTraversalHostNames.Delete, table);
            }
            Term empty = await Call(
                EtsTraversalHostNames.New,
                Term.A(EtsTraversalHostNames.Table),
                Term.List(Term.A(EtsTraversalHostNames.Ordered))
            );
            try
            {
                foreach (var signature in EtsTraversalHostNames.Signatures)
                {
                    Term value = signature.Arity == 1 ? await Call(signature.Function, empty) : await Call(signature.Function, empty, middle);
                    Require(value.Equals(Term.A(EtsTraversalHostNames.End)));
                }
            }
            finally
            {
                _ = await Call(EtsTraversalHostNames.Delete, empty);
            }

            return true;
        });
    }

    internal static async Task HashGroups()
    {
        await using var runtime = new ProcessRuntime();
        Register(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async c =>
        {
            async Task<Term> Call(string f, params Term[] args) => await runtime.Modules.Call(
                c,
                EtsTraversalHostNames.Ets,
                f,
                args
            );
            foreach (string kind in new[] { EtsTraversalHostNames.Set, EtsTraversalHostNames.Bag, EtsTraversalHostNames.Duplicate })
            {
                Term table = await Call(EtsTraversalHostNames.New, Term.A(EtsTraversalHostNames.Table), Term.List(Term.A(kind)));
                try
                {
                    _ = await Call(
                        EtsTraversalHostNames.Insert,
                        table,
                        Term.List(
                            Term.Tuple(Term.I(2), Term.I(20)),
                            Term.Tuple(Term.I(1), Term.I(10)),
                            Term.Tuple(Term.I(2), Term.I(21)),
                            Term.Tuple(Term.I(2), Term.I(20))
                        )
                    );
                    Term first = await Call(EtsTraversalHostNames.First, table);
                    Require(first.Equals(await Call(EtsTraversalHostNames.Last, table)));
                    Require((await Call(EtsTraversalHostNames.FirstLookup, table)).Equals(await Call(EtsTraversalHostNames.LastLookup, table)));
                    var seen = new HashSet<Term>();
                    Term key = first;
                    while (!key.Equals(Term.A(EtsTraversalHostNames.End)))
                    {
                        Require(seen.Add(key) && seen.Count <= 2);
                        Term next = await Call(EtsTraversalHostNames.Next, table, key);
                        Require(next.Equals(await Call(EtsTraversalHostNames.Previous, table, key)));
                        Term lookup = await Call(EtsTraversalHostNames.NextLookup, table, key);
                        Require(lookup.Equals(await Call(EtsTraversalHostNames.PreviousLookup, table, key)));
                        if (!next.Equals(Term.A(EtsTraversalHostNames.End))) Require(lookup.Equals(Term.Tuple(next, await Call(EtsTraversalHostNames.Lookup, table, next))));
                        else Require(lookup.Equals(next));
                        key = next;
                    }
                    Require(seen.SetEquals(new Term[] { Term.I(1), Term.I(2) }));
                    await EtsSelectAccess.BadArgument(() => runtime.Modules.Call(
                        c,
                        EtsTraversalHostNames.Ets,
                        EtsTraversalHostNames.Next,
                        table,
                        Term.I(99)
                    ));
                }
                finally
                {
                    _ = await Call(EtsTraversalHostNames.Delete, table);
                }
            }

            return true;
        });
    }

    internal static async Task RightsAndDetached()
    {
        await using var runtime = new ProcessRuntime();
        Register(runtime);
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        await using var other = new RuntimeNodeFoundationHostActor(runtime);
        Term table = await owner.InvokeAsync(async c => await runtime.Modules.Call(
            c,
            EtsTraversalHostNames.Ets,
            EtsTraversalHostNames.New,
            Term.A(EtsTraversalHostNames.Table),
            Term.List(Term.A(EtsTraversalHostNames.Private))
        ));
        Term row = Term.Tuple(Term.I(1), Term.List(Term.I(10), Term.I(11)));
        _ = await owner.InvokeAsync(async c => await runtime.Modules.Call(
            c,
            EtsTraversalHostNames.Ets,
            EtsTraversalHostNames.Insert,
            table,
            row
        ));
        await other.InvokeAsync(async c =>
        {
            foreach (var signature in EtsTraversalHostNames.Signatures)
                await EtsSelectAccess.BadArgument(() => signature.Arity == 1 ? runtime.Modules.Call(
                    c,
                    EtsTraversalHostNames.Ets,
                    signature.Function,
                    table
                )
           : runtime.Modules.Call(
               c,
               EtsTraversalHostNames.Ets,
               signature.Function,
               table,
               Term.I(1)
           ));

            return true;
        });
        Term detached = await owner.InvokeAsync(async c => await runtime.Modules.Call(
            c,
            EtsTraversalHostNames.Ets,
            EtsTraversalHostNames.FirstLookup,
            table
        ));
        _ = await owner.InvokeAsync(async c => await runtime.Modules.Call(
            c,
            EtsTraversalHostNames.Ets,
            EtsTraversalHostNames.Delete,
            table
        ));
        Require(detached.Equals(Term.Tuple(Term.I(1), Term.List(row))));
        EtsFoundationAccess.Empty(EtsFoundationAccess.Get(runtime));
    }

    internal static async Task Registration()
    {
        await using var runtime = new ProcessRuntime();
        RuntimeNativePrimitiveProviders.Register(runtime, runtime.Modules, RuntimeNativePrimitives.EtsStorageCore);
        await using var foreign = new ProcessRuntime();
        bool refused = false;
        try
        {
            RuntimeBootstrapEtsTraversal416.Register(runtime, foreign.Modules);
        }
        catch (ArgumentException)
        {
            refused = true;
        }
        Require(refused);
        runtime.Modules.Register(
            EtsTraversalHostNames.Ets,
            EtsTraversalHostNames.PreviousLookup,
            2,
            (_, _) => ValueTask.FromResult<Term>(Nil.Value)
        );
        refused = false;
        try
        {
            RuntimeBootstrapEtsTraversal416.Register(runtime, runtime.Modules);
        }
        catch (InvalidOperationException)
        {
            refused = true;
        }
        Require(refused && runtime.NativePrimitives.Bindings.Count == 11);
        foreach (var signature in EtsTraversalHostNames.Signatures)
            Require(runtime.Modules.HasExport(EtsTraversalHostNames.Ets, signature.Function, signature.Arity) == (signature.Function == EtsTraversalHostNames.PreviousLookup));
    }
}
