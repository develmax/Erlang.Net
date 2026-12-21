using Erlang;

namespace Erlang.Tests;

internal static class EtsKeyKernelChecks
{
    private static Term Call(object storage, string name, params object?[] args)
        => (Term)EtsFoundationAccess.Invoke(storage, name, args)!;

    private static async Task<Term> Mutate(object storage, string name, params object?[] args)
        => await ((ValueTask<Term>)EtsFoundationAccess.Invoke(storage, name, args)!);

    private static async Task Delete(object storage, ProcessContext context, Term table)
    {
        var operation = (ValueTask<Term>)EtsFoundationAccess.Invoke(
            storage,
            EtsKeyKernelNames.DeleteTable,
            context,
            table
        )!;
        EtsFoundationAccess.Require((await operation).Equals(Term.A(ErlangBooleanAtoms.True)));
    }

    internal static async Task CodeServerDefaultVectors()
    {
        await using var runtime = new ProcessRuntime(1);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        object storage = EtsFoundationAccess.Get(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term name = Term.A(EtsKeyKernelNames.Name);
            Term named = Call(
                storage,
                EtsKeyKernelNames.New,
                context,
                name,
                Term.List(Term.A(EtsKeyKernelNames.TableKind), Term.A(EtsKeyKernelNames.Protected))
            );
            EtsFoundationAccess.Require(named.Equals(name));
            Term handle = Call(
                storage,
                EtsKeyKernelNames.Whereis,
                context,
                name
            );
            EtsFoundationAccess.Require(handle is ReferenceTerm);
            var tuple = Term.Tuple(Term.A(EtsKeyKernelNames.NameDb), Term.I(407));
            EtsFoundationAccess.Require((await Mutate(
                storage,
                EtsKeyKernelNames.Insert,
                context,
                handle,
                tuple
            )).Equals(Term.A(ErlangBooleanAtoms.True)));
            EtsFoundationAccess.Require(Call(
                storage,
                EtsKeyKernelNames.Lookup,
                context,
                name,
                tuple.Items[0]
            ).Equals(Term.List(tuple)));
            EtsFoundationAccess.Require(Call(
                storage,
                EtsKeyKernelNames.Member,
                context,
                handle,
                tuple.Items[0]
            ).Equals(Term.A(ErlangBooleanAtoms.True)));
            Term unnamed = Call(
                storage,
                EtsKeyKernelNames.New,
                context,
                Term.A(EtsKeyKernelNames.NameDb),
                Nil.Value
            );
            EtsFoundationAccess.Require(unnamed is ReferenceTerm);
            await Delete(storage, context, unnamed);
            await Delete(storage, context, handle);
            EtsFoundationAccess.Require(Call(
                storage,
                EtsKeyKernelNames.Whereis,
                context,
                name
            ).Equals(Term.A(EtsKeyKernelNames.Undefined)));

            return true;
        });
        EtsFoundationAccess.Empty(storage);
        EtsFoundationAccess.Require(!runtime.Modules.HasExport("ets", "new", 2));
    }

    internal static async Task FourFamiliesAndAtomicBatch()
    {
        await using var runtime = new ProcessRuntime(1);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        object storage = EtsFoundationAccess.Get(runtime);
        await actor.InvokeAsync(async context =>
        {
            foreach (string kind in EtsKeyKernelNames.Kinds)
            {
                Term table = Call(
                    storage,
                    EtsKeyKernelNames.New,
                    context,
                    Term.A(EtsKeyKernelNames.Name),
                    Term.List(Term.A(kind))
                );
                var first = Term.Tuple(Term.I(1), Term.I(1));
                var second = Term.Tuple(new FloatTerm(1.0), Term.I(2));
                _ = await Mutate(
                    storage,
                    EtsKeyKernelNames.Insert,
                    context,
                    table,
                    Term.List(first, second, first)
                );
                Term rows = Call(
                    storage,
                    EtsKeyKernelNames.Lookup,
                    context,
                    table,
                    Term.I(1)
                );
                int expected = kind == "duplicate_bag" ? 2 : 1;
                EtsFoundationAccess.Require(Cons.Items(rows).Count() == expected);
                int floats = Cons.Items(Call(
                    storage,
                    EtsKeyKernelNames.Lookup,
                    context,
                    table,
                    new FloatTerm(1.0)
                )).Count();
                EtsFoundationAccess.Require(floats == 1);
                Term before = Call(
                    storage,
                    EtsKeyKernelNames.Lookup,
                    context,
                    table,
                    Term.I(1)
                );
                var accounting = EtsFoundationAccess.Snapshot(storage);
                bool invalid = false;
                try
                {
                    _ = await Mutate(
                        storage,
                        EtsKeyKernelNames.Insert,
                        context,
                        table,
                        Term.List(Term.Tuple(Term.I(1), Term.I(99)), Term.I(7))
                    );
                }
                catch (Exception error) when (error.GetType().Name == EtsKeyKernelNames.FailureType)
                {
                    invalid = true;
                }
                EtsFoundationAccess.Require(invalid && before.Equals(Call(
                    storage,
                    EtsKeyKernelNames.Lookup,
                    context,
                    table,
                    Term.I(1)
                ))
                    && accounting.Equals(EtsFoundationAccess.Snapshot(storage)));
                _ = await Mutate(
                    storage,
                    EtsKeyKernelNames.DeleteKey,
                    context,
                    table,
                    Term.I(1)
                );
                EtsFoundationAccess.Require(Call(
                    storage,
                    EtsKeyKernelNames.Lookup,
                    context,
                    table,
                    Term.I(1)
                ) is Nil);
                await Delete(storage, context, table);
            }

            return true;
        });
        EtsFoundationAccess.Empty(storage);
    }

    internal static async Task ProtectionAndPublicDelete()
    {
        await using var runtime = new ProcessRuntime(1);
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        await using var peer = new RuntimeNodeFoundationHostActor(runtime);
        object storage = EtsFoundationAccess.Get(runtime);
        Term publicTable = await owner.Invoke(context => Call(
            storage,
            EtsKeyKernelNames.New,
            context,
            Term.A(EtsKeyKernelNames.Name),
            Term.List(Term.A(EtsKeyKernelNames.Public))
        ));
        await peer.InvokeAsync(async context =>
 {
     await Delete(storage, context, publicTable);

     return true;
 });
        Term privateTable = await owner.Invoke(context => Call(
            storage,
            EtsKeyKernelNames.New,
            context,
            Term.A(EtsKeyKernelNames.Name),
            Term.List(Term.A(EtsKeyKernelNames.Private), Term.A(EtsKeyKernelNames.Protected))
        ));
        await peer.Invoke(context =>
        {
            bool refused = false;
            try
            {
                _ = Call(
                    storage,
                    EtsKeyKernelNames.Lookup,
                    context,
                    privateTable,
                    Term.I(1)
                );
            }
            catch (Exception error) when (error.GetType().Name == EtsKeyKernelNames.FailureType)
            {
                refused = true;
            }
            EtsFoundationAccess.Require(refused);

            return true;
        });
        await owner.InvokeAsync(async context =>
 {
     await Delete(storage, context, privateTable);

     return true;
 });
        EtsFoundationAccess.Empty(storage);
    }
}
