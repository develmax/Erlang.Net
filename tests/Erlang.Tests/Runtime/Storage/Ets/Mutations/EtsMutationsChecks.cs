using Erlang;
namespace Erlang.Tests;

internal static class EtsMutationsChecks
{
    internal static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(EtsMutationsNames.Failure);
    }

    internal static void Register(ProcessRuntime runtime)
    {
        RuntimeNativePrimitiveProviders.Register(runtime, runtime.Modules, RuntimeNativePrimitives.EtsStorageCore);
        RuntimeBootstrapEtsMutations414.Register(runtime, runtime.Modules);
    }

    internal static async Task Values()
    {
        await using var runtime = new ProcessRuntime();
        Register(runtime);
        RuntimeBootstrapEtsMutations414.Register(runtime, runtime.Modules);
        Require(runtime.NativePrimitives.Bindings.Count == 11);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async c =>
        {
            async Task<Term> Call(string f, params Term[] args) => await runtime.Modules.Call(
                c,
                EtsMutationsNames.Ets,
                f,
                args
            );
            foreach (string kind in new[] { EtsMutationsNames.Set, EtsMutationsNames.Ordered, EtsMutationsNames.Bag, EtsMutationsNames.Duplicate })
            {
                Term table = await Call(EtsMutationsNames.New, Term.A(EtsMutationsNames.Table), Term.List(Term.A(kind)));
                try
                {
                    Term row = Term.Tuple(Term.I(1), Term.I(10));
                    Require((await Call(EtsMutationsNames.InsertNew, table, row)).Equals(Term.A(ErlangBooleanAtoms.True)));
                    Require((await Call(EtsMutationsNames.InsertNew, table, Term.List(Term.Tuple(Term.I(2), Term.I(20)), row)))
                        .Equals(Term.A(ErlangBooleanAtoms.False)));
                    Require((await Call(EtsMutationsNames.Lookup, table, Term.I(2))) is Nil);
                    _ = await Call(EtsMutationsNames.Insert, table, Term.List(row, row, Term.Tuple(Term.I(1), Term.I(11))));
                    _ = await Call(EtsMutationsNames.DeleteObject, table, row);
                    Term remaining = await Call(EtsMutationsNames.Lookup, table, Term.I(1));
                    Require(remaining.Equals(Term.List(Term.Tuple(Term.I(1), Term.I(11)))));
                    Require((await Call(EtsMutationsNames.Take, table, Term.I(1))).Equals(remaining));
                    Require((await Call(EtsMutationsNames.Take, table, Term.I(1))) is Nil);
                    if (kind is EtsMutationsNames.Set or EtsMutationsNames.Ordered)
                    {
                        Require((await Call(
                            EtsMutationsNames.Update,
                            table,
                            Term.I(9),
                            Term.A(EtsMutationsNames.Invalid)
                        ))
                            .Equals(Term.A(ErlangBooleanAtoms.False)));
                        _ = await Call(
                            EtsMutationsNames.Update,
                            table,
                            Term.I(2),
                            Nil.Value,
                            Term.Tuple(Term.I(99), Term.I(20))
                        );
                        Require((await Call(EtsMutationsNames.Lookup, table, Term.I(2))).Equals(Term.List(Term.Tuple(Term.I(2), Term.I(20)))));
                        await EtsSelectAccess.BadArgument(() => runtime.Modules.Call(
                            c,
                            EtsMutationsNames.Ets,
                            EtsMutationsNames.Update,
                            table,
                            Term.I(2),
                            Term.List(Term.Tuple(Term.I(2), Term.I(22)), Term.Tuple(Term.I(1), Term.I(3)))
                        ));
                        Require((await Call(EtsMutationsNames.Lookup, table, Term.I(2))).Equals(Term.List(Term.Tuple(Term.I(2), Term.I(20)))));
                        _ = await Call(
                            EtsMutationsNames.Update,
                            table,
                            Term.I(2),
                            Term.List(Term.Tuple(Term.I(2), Term.I(21)), Term.Tuple(Term.I(2), Term.I(22)))
                        );
                        Require((await Call(EtsMutationsNames.Lookup, table, Term.I(2))).Equals(Term.List(Term.Tuple(Term.I(2), Term.I(22)))));
                    }
                }
                finally
                {
                    _ = await Call(EtsMutationsNames.Delete, table);
                }
            }

            return true;
        });
    }

    internal static async Task HeldReader()
    {
        await using var runtime = new ProcessRuntime();
        Register(runtime);
        object storage = EtsFoundationAccess.Get(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        foreach (string function in new[] { EtsMutationsNames.Take, EtsMutationsNames.DeleteObject, EtsMutationsNames.Update })
        {
            var state = await actor.InvokeAsync(async c =>
            {
                Term table = await runtime.Modules.Call(
                    c,
                    EtsMutationsNames.Ets,
                    EtsMutationsNames.New,
                    Term.A(EtsMutationsNames.Table),
                    Nil.Value
                );
                _ = await runtime.Modules.Call(
                    c,
                    EtsMutationsNames.Ets,
                    EtsMutationsNames.Insert,
                    table,
                    Term.Tuple(Term.I(1), Term.I(10))
                );
                object lease = EtsFoundationAccess.Invoke(
                    storage,
                    EtsFoundationNames.AcquireRead,
                    c,
                    table,
                    1L
                )!;

                return (Table: table, Lease: lease);
            });
            try
            {
                await actor.InvokeAsync(async c =>
                {
                    Term result = function switch
                    {
                        EtsMutationsNames.Take => await runtime.Modules.Call(
                            c,
                            EtsMutationsNames.Ets,
                            function,
                            state.Table,
                            Term.I(1)
                        ),
                        EtsMutationsNames.DeleteObject => await runtime.Modules.Call(
                            c,
                            EtsMutationsNames.Ets,
                            function,
                            state.Table,
                            Term.Tuple(Term.I(1), Term.I(10))
                        ),
                        _ => await runtime.Modules.Call(
                            c,
                            EtsMutationsNames.Ets,
                            function,
                            state.Table,
                            Term.I(1),
                            Term.Tuple(Term.I(2), Term.I(99))
                        )
                    };
                    Term old = (Term)EtsFoundationAccess.Invoke(state.Lease, EtsFoundationNames.Materialize, CancellationToken.None)!;
                    Require(old.Equals(Term.Tuple(Term.I(1), Term.I(10))));
                    if (function == EtsMutationsNames.Take) Require(result.Equals(Term.List(old)));

                    return true;
                });
            }
            finally
            {
                ((IDisposable)state.Lease).Dispose();
                _ = await actor.InvokeAsync(async c => await runtime.Modules.Call(
                    c,
                    EtsMutationsNames.Ets,
                    EtsMutationsNames.Delete,
                    state.Table
                ));
            }
        }
        EtsFoundationAccess.Empty(storage);
    }
}
