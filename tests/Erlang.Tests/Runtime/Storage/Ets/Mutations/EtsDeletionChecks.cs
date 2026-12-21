using Erlang;
namespace Erlang.Tests;

internal static class EtsDeletionChecks
{
    private static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(EtsDeletionNames.Failure);
    }

    internal static async Task Kernels()
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(registry =>
        {
            RuntimeNativePrimitiveProviders.Register(runtime, registry, RuntimeNativePrimitives.EtsStorageCore);
            RuntimeBootstrapEtsDeletion.Register(runtime, registry);
            RuntimeBootstrapEtsDeletion.Register(runtime, registry);
        });
        // The separate opt-in must not change the existing selected-provider ledger.
        Require(runtime.NativePrimitives.Bindings.Count == 11);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            async Task<Term> Call(string function, params Term[] args) => await runtime.Modules.Call(
                context,
                EtsDeletionNames.Ets,
                function,
                args
            );
            foreach (string kind in new[] { EtsDeletionNames.Set, EtsDeletionNames.Ordered, EtsDeletionNames.Bag, EtsDeletionNames.Duplicate })
            {
                Term table = await Call(
                    EtsDeletionNames.New,
                    Term.A(EtsDeletionNames.Table),
                    Term.List(Term.A(EtsDeletionNames.Named), Term.A(EtsDeletionNames.Public), Term.A(kind))
                );
                try
                {
                    _ = await Call(
                        EtsDeletionNames.Insert,
                        table,
                        Term.List(
                            Term.Tuple(Term.I(1), Term.A(EtsDeletionNames.Remove)),
                            Term.Tuple(Term.I(2), Term.A(EtsDeletionNames.Keep)),
                            Term.Tuple(Term.I(3), Term.A(EtsDeletionNames.Remove))
                        )
                    );
                    Term pattern = Term.Tuple(Term.A(EtsDeletionNames.Wildcard), Term.A(EtsDeletionNames.Remove));
                    Term spec = Term.List(Term.Tuple(pattern, Nil.Value, Term.List(Term.A(ErlangBooleanAtoms.True))));
                    Require((await Call(EtsDeletionNames.InternalDelete, table, spec)).Equals(Term.I(2)));
                    Require((await Call(EtsDeletionNames.Lookup, table, Term.I(1))).Equals(Nil.Value));
                    Require((await Call(EtsDeletionNames.Lookup, table, Term.I(2))).Equals(Term.List(Term.Tuple(Term.I(2), Term.A(EtsDeletionNames.Keep)))));
                    Require((await Call(EtsDeletionNames.InternalDelete, table, Nil.Value)).Equals(Term.I(0)));
                    Term falseSpec = Term.List(Term.Tuple(Term.A(EtsDeletionNames.Wildcard), Nil.Value, Term.List(Term.A(ErlangBooleanAtoms.False))));
                    Require((await Call(EtsDeletionNames.InternalDelete, table, falseSpec)).Equals(Term.I(0)));
                    Term holder = Term.Tuple(Term.A(EtsDeletionNames.Holder), Term.I(123));
                    Require((await Call(EtsDeletionNames.DeleteAll, table, holder)).Equals(holder));
                    Require((await Call(EtsDeletionNames.DeleteAll, table, Term.A(EtsDeletionNames.Undefined))).Equals(Term.I(1)));
                    Require((await Call(EtsDeletionNames.DeleteAll, table, Term.A(EtsDeletionNames.Undefined))).Equals(Term.I(0)));
                }
                finally
                {
                    _ = await Call(EtsDeletionNames.Delete, table);
                }
            }

            return true;
        });
    }

    internal static async Task InvalidDoesNotMutate()
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(registry =>
        {
            RuntimeNativePrimitiveProviders.Register(runtime, registry, RuntimeNativePrimitives.EtsStorageCore);
            RuntimeBootstrapEtsDeletion.Register(runtime, registry);
        });
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term table = await runtime.Modules.Call(
                context,
                EtsDeletionNames.Ets,
                EtsDeletionNames.New,
                Term.A(EtsDeletionNames.Table),
                Term.List(Term.A(EtsDeletionNames.Named), Term.A(EtsDeletionNames.Private))
            );
            Term value = Term.Tuple(Term.I(1), Term.A(EtsDeletionNames.Keep));
            _ = await runtime.Modules.Call(
                context,
                EtsDeletionNames.Ets,
                EtsDeletionNames.Insert,
                table,
                value
            );
            bool invalid = false;
            try
            {
                _ = await runtime.Modules.Call(
                    context,
                    EtsDeletionNames.Ets,
                    EtsDeletionNames.InternalDelete,
                    table,
                    Term.A(EtsDeletionNames.Invalid)
                );
            }
            catch (ErlangException error) when (error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
            {
                invalid = true;
            }
            Require(invalid);
            Require((await runtime.Modules.Call(
                context,
                EtsDeletionNames.Ets,
                EtsDeletionNames.Lookup,
                table,
                Term.I(1)
            )).Equals(Term.List(value)));

            return true;
        });
    }
}
