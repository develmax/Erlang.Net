using Erlang;
namespace Erlang.Tests;

internal static class EtsQueriesChecks
{
    private static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(EtsQueriesNames.Failure);
    }

    private static Term Specification(Term body) => Term.List(Term.Tuple(
        Term.A(MatchSpecNames.Wildcard), Nil.Value, Term.List(body)));

    internal static async Task Values()
    {
        await using var runtime = new ProcessRuntime();
        RuntimeNativePrimitiveProviders.Register(runtime, runtime.Modules, RuntimeNativePrimitives.EtsStorageCore);
        Require(!runtime.Modules.HasExport(EtsQueriesNames.Ets, EtsQueriesNames.Count, 2));
        RuntimeBootstrapEtsQueries414.Register(runtime, runtime.Modules);
        RuntimeBootstrapEtsQueries414.Register(runtime, runtime.Modules);
        Require(runtime.NativePrimitives.Bindings.Count == 11);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            async Task<Term> Call(string function, params Term[] args) => await runtime.Modules.Call(
                context,
                EtsQueriesNames.Ets,
                function,
                args
            );
            foreach (string kind in new[] { EtsQueriesNames.Set, EtsQueriesNames.Ordered,
                EtsQueriesNames.Bag, EtsQueriesNames.Duplicate })
            {
                Term table = await Call(
                    EtsQueriesNames.New,
                    Term.A(EtsQueriesNames.Table),
                    Term.List(Term.A(EtsQueriesNames.Named), Term.A(EtsQueriesNames.Public), Term.A(kind))
                );
                try
                {
                    Term rows = Term.List(Term.Tuple(Term.I(3), Term.I(30)), Term.Tuple(Term.I(1), Term.I(10)), Term.Tuple(Term.I(2), Term.I(20)));
                    _ = await Call(EtsQueriesNames.Insert, table, rows);
                    Require((await Call(EtsQueriesNames.Count, table, Specification(Term.A(ErlangBooleanAtoms.True)))).Equals(Term.I(3)));
                    Require((await Call(EtsQueriesNames.Count, table, Specification(Term.A(ErlangBooleanAtoms.False)))).Equals(Term.I(0)));
                    Require((await Call(EtsQueriesNames.Count, table, Specification(Term.I(42)))).Equals(Term.I(0)));
                    Require((await Call(EtsQueriesNames.Count, table, Nil.Value)).Equals(Term.I(0)));
                    Require((await Call(EtsQueriesNames.Match, table, Term.Tuple(Term.I(2), Term.A(MatchSpecNames.Wildcard))))
                        .Equals(Term.List(Term.Tuple(Term.I(2), Term.I(20)))));
                    Term reverse = await Call(EtsQueriesNames.Reverse, table, Specification(Term.A(MatchSpecNames.Whole)));
                    Require(Cons.Items(reverse).Count() == 3);
                    if (kind == EtsQueriesNames.Ordered)
                        Require(reverse.Equals(Term.List(Term.Tuple(Term.I(3), Term.I(30)), Term.Tuple(Term.I(2), Term.I(20)), Term.Tuple(Term.I(1), Term.I(10)))));
                }
                finally
                {
                    _ = await Call(EtsQueriesNames.Delete, table);
                }
            }

            return true;
        });
    }

    internal static async Task Permissions()
    {
        await using var runtime = new ProcessRuntime();
        RuntimeNativePrimitiveProviders.Register(runtime, runtime.Modules, RuntimeNativePrimitives.EtsStorageCore);
        RuntimeBootstrapEtsQueries414.Register(runtime, runtime.Modules);
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        await using var other = new RuntimeNodeFoundationHostActor(runtime);
        foreach (string access in new[] { EtsQueriesNames.Private, EtsQueriesNames.Protected })
        {
            Term table = await owner.InvokeAsync(async c => await runtime.Modules.Call(
                c,
                EtsQueriesNames.Ets,
                EtsQueriesNames.New,
                Term.A(EtsQueriesNames.Table),
                Term.List(Term.A(access))
            ));
            Term row = Term.Tuple(Term.I(1), Term.I(10));
            _ = await owner.InvokeAsync(async c => await runtime.Modules.Call(
                c,
                EtsQueriesNames.Ets,
                EtsQueriesNames.Insert,
                table,
                row
            ));
            try
            {
                foreach (string function in new[] { EtsQueriesNames.Match, EtsQueriesNames.Count, EtsQueriesNames.Reverse })
                {
                    bool refused = await other.InvokeAsync(async c =>
                    {
                        try
                        {
                            _ = await runtime.Modules.Call(
                                c,
                                EtsQueriesNames.Ets,
                                function,
                                table,
                                function == EtsQueriesNames.Match ? Term.A(MatchSpecNames.Wildcard) : Specification(Term.A(ErlangBooleanAtoms.True))
                            );

                            return false;
                        }
                        catch (ErlangException e) when (e.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
                        {
                            return true;
                        }
                    });
                    Require(refused == (access == EtsQueriesNames.Private));
                }
                await owner.InvokeAsync(async c =>
                {
                    foreach (string function in new[] { EtsQueriesNames.Count, EtsQueriesNames.Reverse })
                        await EtsSelectAccess.BadArgument(() => runtime.Modules.Call(
                            c,
                            EtsQueriesNames.Ets,
                            function,
                            table,
                            Term.A(EtsQueriesNames.Invalid)
                        ));
                    Require((await runtime.Modules.Call(
                        c,
                        EtsQueriesNames.Ets,
                        EtsQueriesNames.Lookup,
                        table,
                        Term.I(1)
                    )).Equals(Term.List(row)));

                    return true;
                });
            }
            finally
            {
                _ = await owner.InvokeAsync(async c => await runtime.Modules.Call(
                    c,
                    EtsQueriesNames.Ets,
                    EtsQueriesNames.Delete,
                    table
                ));
            }
        }
    }

    internal static async Task Registration()
    {
        await using var runtime = new ProcessRuntime();
        RuntimeNativePrimitiveProviders.Register(runtime, runtime.Modules, RuntimeNativePrimitives.EtsStorageCore);
        await using var foreign = new ProcessRuntime();
        bool foreignRefused = false;
        try
        {
            RuntimeBootstrapEtsQueries414.Register(runtime, foreign.Modules);
        }
        catch (ArgumentException)
        {
            foreignRefused = true;
        }
        Require(foreignRefused);
        ErlangFunction occupied = (_, _) => ValueTask.FromResult<Term>(Nil.Value);
        runtime.Modules.Register(
            EtsQueriesNames.Ets,
            EtsQueriesNames.Reverse,
            2,
            occupied
        );
        bool conflictRefused = false;
        try
        {
            RuntimeBootstrapEtsQueries414.Register(runtime, runtime.Modules);
        }
        catch (InvalidOperationException)
        {
            conflictRefused = true;
        }
        Require(conflictRefused && !runtime.Modules.HasExport(EtsQueriesNames.Ets, EtsQueriesNames.Match, 2)
            && !runtime.Modules.HasExport(EtsQueriesNames.Ets, EtsQueriesNames.Count, 2)
            && runtime.Modules.HasExport(EtsQueriesNames.Ets, EtsQueriesNames.Reverse, 2)
            && runtime.NativePrimitives.Bindings.Count == 11);
    }
}
