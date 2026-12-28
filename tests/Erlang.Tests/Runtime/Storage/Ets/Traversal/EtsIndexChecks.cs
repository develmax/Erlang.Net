using System.Collections;
using System.Numerics;
using System.Reflection;
using Erlang;
namespace Erlang.Tests;

internal static class EtsIndexChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(EtsIndexTestNames.Failure);
    }

    private static void Install(ProcessRuntime runtime)
    {
        RuntimeNativePrimitiveProviders.Register(runtime, runtime.Modules, RuntimeNativePrimitives.EtsStorageCore);
        RuntimeBootstrapEtsDeletion.Register(runtime, runtime.Modules);
        RuntimeBootstrapEtsMutations414.Register(runtime, runtime.Modules);
        RuntimeBootstrapEtsCounter417.Register(runtime, runtime.Modules);
        RuntimeBootstrapEtsTraversal416.Register(runtime, runtime.Modules);
        RuntimeBootstrapEtsFixation420.Register(runtime, runtime.Modules);
    }

    private static ValueTask<Term> Call(
        ProcessRuntime runtime,
        ProcessContext context,
        string name,
        params Term[] arguments
    ) => runtime.Modules.Call(
        context,
        EtsIndexTestNames.Module,
        name,
        arguments
    );

    private static Task<Term> Create(ProcessRuntime runtime, RuntimeNodeFoundationHostActor actor, string kind) => actor.InvokeAsync(async context => await Call(
        runtime,
        context,
        EtsIndexTestNames.New,
        Term.A(EtsIndexTestNames.Name),
        Term.List(Term.A(EtsIndexTestNames.Public), Term.A(kind))
    ));

    private static object Property(object target, string name) => target.GetType().GetProperty(name, Members)!.GetValue(target)!;

    private static int Extent(object storage, Term table) => (int)Property(
        Property(EtsFoundationAccess.Invoke(storage, EtsIndexTestNames.Resolve, table)!, EtsIndexTestNames.Index),
        EtsIndexTestNames.BucketCount
    );

    private static async Task Drain(object storage) => await (Task)EtsFoundationAccess.Invoke(storage, EtsIndexTestNames.Drain)!;

    private static Term Rows(int start, int count) => Cons.From(Enumerable.Range(start, count).Select(key => Term.Tuple(Term.I(key), Term.I(key))));

    internal static async Task Binding()
    {
        await using var runtime = new ProcessRuntime(1);
        Require(!runtime.Modules.HasExport(EtsIndexTestNames.Module, EtsIndexTestNames.Fix, 2));
        RuntimeBootstrapEtsFixation420.Register(runtime, runtime.Modules);
        RuntimeBootstrapEtsFixation420.Register(runtime, runtime.Modules);
        Require(runtime.Modules.HasExport(EtsIndexTestNames.Module, EtsIndexTestNames.Slot, 2) && runtime.Modules.SourceOwner(EtsIndexTestNames.Module, EtsIndexTestNames.Slot, 2) is null);
        await using var foreign = new ProcessRuntime(1);
        bool refused = false;
        try
        {
            RuntimeBootstrapEtsFixation420.Register(runtime, foreign.Modules);
        }
        catch (ArgumentException)
        {
            refused = true;
        }
        Require(refused && !foreign.Modules.HasExport(EtsIndexTestNames.Module, EtsIndexTestNames.Fix, 2));
        await using var rollback = new ProcessRuntime(1);
        var expected = new InvalidOperationException(EtsIndexTestNames.Failure);
        try
        {
            await rollback.InitializeModulesAsync(registry =>
            {
                RuntimeBootstrapEtsFixation420.Register(rollback, registry);
                throw expected;
            });
        }
        catch (InvalidOperationException error) when (ReferenceEquals(error, expected)) { }
        Require(!rollback.Modules.HasExport(EtsIndexTestNames.Module, EtsIndexTestNames.Fix, 2) && !rollback.Modules.HasExport(EtsIndexTestNames.Module, EtsIndexTestNames.Slot, 2));
    }

    internal static async Task Buckets()
    {
        await using var runtime = new ProcessRuntime(2);
        Install(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        object storage = EtsFoundationAccess.Get(runtime);
        Term table = await Create(runtime, actor, EtsIndexTestNames.Set);
        await actor.InvokeAsync(async context =>
        {
            _ = await Call(
                runtime,
                context,
                EtsIndexTestNames.Insert,
                table,
                Rows(0, EtsIndexTestNames.Rows)
            );
            int first = Extent(storage, table);
            Require(first == EtsIndexTestNames.Rows);
            var actual = new HashSet<Term>();
            for (int slot = 0; slot < first; slot++) foreach (var row in Cons.Items(await Call(
                runtime,
                context,
                EtsIndexTestNames.Slot,
                table,
                Term.I(slot)
            ))) Require(actual.Add(row));
            Require(actual.SetEquals(Cons.Items(Rows(0, EtsIndexTestNames.Rows))));
            Require((await Call(
                runtime,
                context,
                EtsIndexTestNames.Slot,
                table,
                Term.I(first)
            )).Equals(Term.A(EtsIndexTestNames.End)));
            _ = await Call(
                runtime,
                context,
                EtsIndexTestNames.Fix,
                table,
                Term.A(EtsIndexTestNames.True)
            );
            _ = await Call(
                runtime,
                context,
                EtsIndexTestNames.Insert,
                table,
                Rows(EtsIndexTestNames.Rows, EtsIndexTestNames.More)
            );
            Require(Extent(storage, table) == first);
            for (int key = 0; key < EtsIndexTestNames.Rows + EtsIndexTestNames.More; key++)
            {
                Require((await Call(
                    runtime,
                    context,
                    EtsIndexTestNames.Lookup,
                    table,
                    Term.I(key)
                )).Equals(Term.List(Term.Tuple(Term.I(key), Term.I(key)))));
            }
            _ = await Call(
                runtime,
                context,
                EtsIndexTestNames.Fix,
                table,
                Term.A(EtsIndexTestNames.False)
            );
            // Releasing fixation and replacing an existing row do not split buckets.
            Require(Extent(storage, table) == first);
            _ = await Call(
                runtime,
                context,
                EtsIndexTestNames.Insert,
                table,
                Rows(0, 1)
            );
            Require(Extent(storage, table) == first);

            // OTP 29.2.1 erl_db_hash.c catches up by at most five slots per new key.
            int keyToInsert = EtsIndexTestNames.Rows + EtsIndexTestNames.More;
            foreach (int expected in new[] { 265, 270, 275, 280, 285, 290, 295, 300, 305, 310, 311 })
            {
                _ = await Call(
                    runtime,
                    context,
                    EtsIndexTestNames.Insert,
                    table,
                    Rows(keyToInsert++, 1)
                );
                Require(Extent(storage, table) == expected);
            }
            bool raw = false;
            try
            {
                _ = EtsFoundationAccess.Invoke(
                    storage,
                    EtsIndexTestNames.Store,
                    context,
                    table,
                    Term.Tuple(Term.I(-1))
                );
            }
            catch (InvalidOperationException)
            {
                raw = true;
            }
            Require(raw);

            return true;
        });
    }

    internal static async Task ExactIntegerKeys()
    {
        await using var runtime = new ProcessRuntime(2);
        Install(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            ValueTask<Term> Invoke(string name, params Term[] arguments) => Call(
                runtime,
                context,
                name,
                arguments
            );

            Term table = await Invoke(
                EtsIndexTestNames.New,
                Term.A(EtsIndexTestNames.Name),
                Term.List(
                    Term.A(EtsIndexTestNames.Set),
                    Term.A(EtsIndexTestNames.Public),
                    Term.Tuple(Term.A(EtsIndexTestNames.KeyPosition), Term.I(2))
                )
            );
            Term integer = Term.I(1);
            Term floating = new FloatTerm(1.0);
            Term large = new Integer(BigInteger.One << 100);
            Term first = Term.A(EtsIndexTestNames.First);
            Term second = Term.A(EtsIndexTestNames.Second);
            Term integerRow = Term.Tuple(first, integer, Term.I(4));
            Term floatingRow = Term.Tuple(first, floating, Term.I(8));
            Term initialLargeRow = Term.Tuple(first, large, Term.I(12));
            Term finalLargeRow = Term.Tuple(second, large, Term.I(16));

            Require((await Invoke(
                EtsIndexTestNames.Insert,
                table,
                Term.List(
                    integerRow,
                    floatingRow,
                    initialLargeRow,
                    finalLargeRow
                )
            )).Equals(Term.A(EtsIndexTestNames.True)));
            Require((await Invoke(EtsIndexTestNames.Lookup, table, large)).Equals(Term.List(finalLargeRow)));
            Require((await Invoke(EtsIndexTestNames.Lookup, table, integer)).Equals(Term.List(integerRow)));
            Require((await Invoke(EtsIndexTestNames.Lookup, table, floating)).Equals(Term.List(floatingRow)));

            _ = await Invoke(EtsIndexTestNames.Fix, table, Term.A(EtsIndexTestNames.True));
            Term replacement = Term.Tuple(second, integer, Term.I(20));
            Require((await Invoke(EtsIndexTestNames.InsertNew, table, replacement)).Equals(Term.A(EtsIndexTestNames.False)));
            _ = await Invoke(EtsIndexTestNames.Delete, table, integer);
            Require(await Invoke(EtsIndexTestNames.Lookup, table, integer) is Nil);
            Require((await Invoke(EtsIndexTestNames.InsertNew, table, replacement)).Equals(Term.A(EtsIndexTestNames.True)));
            Require((await Invoke(
                EtsIndexTestNames.Counter,
                table,
                integer,
                Term.I(2)
            )).Equals(Term.I(22)));
            _ = await Invoke(EtsIndexTestNames.Fix, table, Term.A(EtsIndexTestNames.False));

            Require((await Invoke(
                EtsIndexTestNames.Lookup,
                table,
                integer
            )).Equals(Term.List(Term.Tuple(second, integer, Term.I(22)))));
            Require((await Invoke(EtsIndexTestNames.Lookup, table, floating)).Equals(Term.List(floatingRow)));
            Require((await Invoke(EtsIndexTestNames.Lookup, table, large)).Equals(Term.List(finalLargeRow)));

            return true;
        });
    }

    internal static async Task Fixed()
    {
        await using var runtime = new ProcessRuntime(2);
        Install(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        object storage = EtsFoundationAccess.Get(runtime);
        Term table = await Create(runtime, actor, EtsIndexTestNames.Bag);
        await actor.InvokeAsync(async context =>
        {
            _ = await Call(
                runtime,
                context,
                EtsIndexTestNames.Insert,
                table,
                Term.List(Term.Tuple(Term.I(42), Term.A(EtsIndexTestNames.First)), Term.Tuple(Term.I(42), Term.A(EtsIndexTestNames.Second)))
            );
            _ = await Call(
                runtime,
                context,
                EtsIndexTestNames.Fix,
                table,
                Term.A(EtsIndexTestNames.True)
            );
            _ = await Call(
                runtime,
                context,
                EtsIndexTestNames.Fix,
                table,
                Term.A(EtsIndexTestNames.True)
            );
            _ = await Call(
                runtime,
                context,
                EtsIndexTestNames.Delete,
                table,
                Term.I(42)
            );
            Require((int)EtsFoundationAccess.Snapshot(storage)[EtsIndexTestNames.LiveObjects]! == 0);
            Require((long)EtsFoundationAccess.Snapshot(storage)[EtsIndexTestNames.Payloads]! == 1);
            Require(await Call(
                runtime,
                context,
                EtsIndexTestNames.Lookup,
                table,
                Term.I(42)
            ) is Nil);
            Require((await Call(
                runtime,
                context,
                EtsIndexTestNames.Next,
                table,
                Term.I(42)
            )).Equals(Term.A(EtsIndexTestNames.End)));
            _ = await Call(
                runtime,
                context,
                EtsIndexTestNames.Fix,
                table,
                Term.A(EtsIndexTestNames.False)
            );
            Require((long)EtsFoundationAccess.Snapshot(storage)[EtsIndexTestNames.Payloads]! == 1);
            _ = await Call(
                runtime,
                context,
                EtsIndexTestNames.Fix,
                table,
                Term.A(EtsIndexTestNames.False)
            );
            Require((long)EtsFoundationAccess.Snapshot(storage)[EtsIndexTestNames.Payloads]! == 0);
            bool refused = false;
            try
            {
                _ = await Call(
                    runtime,
                    context,
                    EtsIndexTestNames.Next,
                    table,
                    Term.I(42)
                );
            }
            catch (ErlangException)
            {
                refused = true;
            }
            Require(refused);

            return true;
        });
    }

    internal static async Task Death()
    {
        await using var runtime = new ProcessRuntime(2);
        Install(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        var fixer = new RuntimeNodeFoundationHostActor(runtime);
        object storage = EtsFoundationAccess.Get(runtime);
        Term table = await Create(runtime, actor, EtsIndexTestNames.Set);
        try
        {
            _ = await actor.InvokeAsync(async context => await Call(
                runtime,
                context,
                EtsIndexTestNames.Insert,
                table,
                Term.Tuple(Term.I(42), Term.I(1))
            ));
            _ = await fixer.InvokeAsync(async context => await Call(
                runtime,
                context,
                EtsIndexTestNames.Fix,
                table,
                Term.A(EtsIndexTestNames.True)
            ));
            _ = await actor.InvokeAsync(async context => await Call(
                runtime,
                context,
                EtsIndexTestNames.Delete,
                table,
                Term.I(42)
            ));
            Require((long)EtsFoundationAccess.Snapshot(storage)[EtsIndexTestNames.Payloads]! == 1);
            await fixer.DisposeAsync();
            Require((long)EtsFoundationAccess.Snapshot(storage)[EtsIndexTestNames.Payloads]! == 0);
            await using var second = new RuntimeNodeFoundationHostActor(runtime);
            _ = await second.InvokeAsync(async context => await Call(
                runtime,
                context,
                EtsIndexTestNames.Fix,
                table,
                Term.A(EtsIndexTestNames.True)
            ));
            _ = await actor.InvokeAsync(async context => await Call(
                runtime,
                context,
                EtsIndexTestNames.Delete,
                table
            ));
            await Drain(storage);
            var fixing = (IDictionary)storage.GetType().GetField(EtsIndexTestNames.Fixers, Members)!.GetValue(storage)!;
            Require(fixing.Count == 0);
            EtsFoundationAccess.Empty(storage);
        }
        finally
        {
            await fixer.DisposeAsync();
        }
    }

    internal static async Task Mutations()
    {
        await using var runtime = new ProcessRuntime(2);
        Install(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        Term table = await Create(runtime, actor, EtsIndexTestNames.Ordered);
        await actor.InvokeAsync(async context =>
        {
            _ = await Call(
                runtime,
                context,
                EtsIndexTestNames.Insert,
                table,
                Term.List(Term.Tuple(Term.I(3), Term.I(30)), Term.Tuple(Term.I(1), Term.I(10)), Term.Tuple(Term.I(2), Term.I(20)))
            );
            _ = await Call(
                runtime,
                context,
                EtsIndexTestNames.Counter,
                table,
                Term.I(2),
                Term.I(5)
            );
            _ = await Call(
                runtime,
                context,
                EtsIndexTestNames.Update,
                table,
                Term.I(3),
                Term.Tuple(Term.I(2), Term.I(35))
            );
            Require((await Call(
                runtime,
                context,
                EtsIndexTestNames.Slot,
                table,
                Term.I(1)
            )).Equals(Term.List(Term.Tuple(Term.I(2), Term.I(25)))));
            _ = await Call(
                runtime,
                context,
                EtsIndexTestNames.DeleteObject,
                table,
                Term.Tuple(Term.I(1), Term.I(10))
            );
            Require((await Call(
                runtime,
                context,
                EtsIndexTestNames.Take,
                table,
                Term.I(2)
            )).Equals(Term.List(Term.Tuple(Term.I(2), Term.I(25)))));
            Require((await Call(
                runtime,
                context,
                EtsIndexTestNames.Slot,
                table,
                Term.I(0)
            )).Equals(Term.List(Term.Tuple(Term.I(3), Term.I(35)))));
            Require((await Call(
                runtime,
                context,
                EtsIndexTestNames.AllDelete,
                table,
                Term.A(EtsIndexTestNames.Undefined)
            )).Equals(Term.I(1)));
            Require((await Call(
                runtime,
                context,
                EtsIndexTestNames.Slot,
                table,
                Term.I(0)
            )).Equals(Term.A(EtsIndexTestNames.End)));

            return true;
        });
    }
}
