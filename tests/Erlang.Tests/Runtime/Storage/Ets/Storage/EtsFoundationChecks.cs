using System.Numerics;
using System.Runtime.CompilerServices;
using Erlang;

namespace Erlang.Tests;

internal static class EtsFoundationChecks
{
    internal static async Task DetachedGraphAndRollback()
    {
        await using var runtime = new ProcessRuntime(1);
        await using var foreign = new ProcessRuntime(1);
        EtsFoundationAccess.Require(EtsFoundationAccess.Unallocated(runtime));
        int exports = runtime.Modules.Exports.Count;
        object store = EtsFoundationAccess.Get(runtime);
        EtsFoundationAccess.Empty(store);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await using var foreignActor = new RuntimeNodeFoundationHostActor(foreign);
        Term table = await actor.Invoke(context => EtsFoundationAccess.Create(store, context));
        var foreignContext = await foreignActor.Ready;
        object foreignStorage = EtsFoundationAccess.Get(foreign);
        Term foreignTable = await foreignActor.Invoke(context => EtsFoundationAccess.Create(foreignStorage, context));
        var partial = await actor.Invoke(context =>
        {
            Term deep = Nil.Value;
            for (int index = 0; index < EtsFoundationNames.DeepConsCount; index++) deep = new Cons(Term.I(index), deep);
            var shared = Term.Tuple(Term.A(EtsFoundationNames.Marker), new Integer(BigInteger.One << EtsFoundationNames.BigIntegerShift));
            var source = Term.Tuple(
                deep,
                shared,
                shared,
                new BitString(new byte[] { 0xAB, 0x80 }, 9),
                new FloatTerm(-0.0)
            );
            long id = EtsFoundationAccess.Store(
                store,
                context,
                table,
                source
            );
            var copied = (TupleTerm)EtsFoundationAccess.Read(
                store,
                context,
                table,
                id
            );
            EtsFoundationAccess.Require(!ReferenceEquals(source, copied) && !ReferenceEquals(source.Items[1], copied.Items[1]));
            EtsFoundationAccess.Require(ReferenceEquals(copied.Items[1], copied.Items[2]));
            EtsFoundationAccess.Require(Cons.Items(copied.Items[0]).Count() == EtsFoundationNames.DeepConsCount);
            EtsFoundationAccess.Require(copied.Items[1].Equals(shared) && copied.Items[2].Equals(shared));
            EtsFoundationAccess.Require(copied.Items[3].Equals(source.Items[3])
                && BitConverter.DoubleToInt64Bits(((FloatTerm)copied.Items[4]).Value) == BitConverter.DoubleToInt64Bits(-0.0));
            var before = EtsFoundationAccess.Snapshot(store);
            var fun = new FunctionTerm(0, static (_, _) => throw new InvalidOperationException(EtsFoundationNames.Failure));
            WeakReference<ReferenceTerm> rejectedResource = RejectAfterResourcePrefix(
                store,
                context,
                table,
                fun
            );
            bool rejectedFunction = false;
            try
            {
                EtsFoundationAccess.Store(
                    store,
                    context,
                    table,
                    Term.Tuple(Term.I(1), fun)
                );
            }
            catch (NotSupportedException error) when (error.Message == EtsFoundationNames.UnsupportedFunction)
            {
                rejectedFunction = true;
            }
            EtsFoundationAccess.Require(rejectedFunction && before.Equals(EtsFoundationAccess.Snapshot(store)));
            bool rejectedDomain = false;
            try
            {
                EtsFoundationAccess.Store(
                    store,
                    context,
                    table,
                    Term.Tuple(foreignContext.Self)
                );
            }
            catch (ArgumentException)
            {
                rejectedDomain = true;
            }
            EtsFoundationAccess.Require(rejectedDomain && before.Equals(EtsFoundationAccess.Snapshot(store)));
            bool rejectedActor = false;
            try
            {
                EtsFoundationAccess.Create(store, foreignContext);
            }
            catch (ArgumentException error) when (error.Message == EtsFoundationNames.Foreign)
            {
                rejectedActor = true;
            }
            EtsFoundationAccess.Require(rejectedActor);
            bool foreignTableRejected = false;
            try
            {
                EtsFoundationAccess.Read(
                    store,
                    context,
                    foreignTable,
                    1
                );
            }
            catch (InvalidOperationException)
            {
                foreignTableRejected = true;
            }
            EtsFoundationAccess.Require(foreignTableRejected);
            EtsFoundationAccess.Invoke(
                store,
                EtsFoundationNames.Destroy,
                context,
                table
            );
            EtsFoundationAccess.Empty(store);

            return rejectedResource;
        });
        for (int n = 0; n < EtsFoundationNames.CollectionAttempts && EtsFoundationAccess.Alive(partial); n++) EtsFoundationAccess.Collect();
        EtsFoundationAccess.Require(!EtsFoundationAccess.Alive(partial));
        EtsFoundationAccess.Require(runtime.Modules.Exports.Count == exports
            && !runtime.Modules.HasExport(EtsFoundationNames.Ets, EtsFoundationNames.New, 2));
    }

    internal static async Task IdentityAndOwnerDeath()
    {
        await using var runtime = new ProcessRuntime(1);
        object store = EtsFoundationAccess.Get(runtime);
        await using var reader = new RuntimeNodeFoundationHostActor(runtime);
        Term stale;
        await using (var owner = new RuntimeNodeFoundationHostActor(runtime))
        {
            stale = await owner.Invoke(context => EtsFoundationAccess.Create(store, context, true));
            long slot = await owner.Invoke(context => EtsFoundationAccess.Store(
                store,
                context,
                stale,
                Term.Tuple(Term.I(1))
            ));
            await owner.Invoke(context =>
            {
                bool duplicateRejected = false;
                try
                {
                    EtsFoundationAccess.Create(store, context, true);
                }
                catch (InvalidOperationException)
                {
                    duplicateRejected = true;
                }
                EtsFoundationAccess.Require(duplicateRejected);
                Term imported = runtime.ImportExternalTerm(ExternalTermFormat.Encode(stale)).Term;
                EtsFoundationAccess.Require(imported.Equals(stale)
                    && EtsFoundationAccess.Read(
                        store,
                        context,
                        imported,
                        slot
                    ).Equals(Term.Tuple(Term.I(1))));

                return true;
            });
            Term privateTable = await owner.Invoke(context => EtsFoundationAccess.Create(
                store,
                context,
                false,
                EtsFoundationNames.Private
            ));
            long privateSlot = await owner.Invoke(context => EtsFoundationAccess.Store(
                store,
                context,
                privateTable,
                Term.Tuple(Term.I(1))
            ));
            Term publicTable = await owner.Invoke(context => EtsFoundationAccess.Create(
                store,
                context,
                false,
                EtsFoundationNames.Public
            ));
            await reader.Invoke(context =>
            {
                EtsFoundationAccess.Require(EtsFoundationAccess.Read(
                    store,
                    context,
                    Term.A(EtsFoundationNames.Name),
                    slot
                ).Equals(Term.Tuple(Term.I(1))));
                bool denied = false;
                try
                {
                    EtsFoundationAccess.Store(
                        store,
                        context,
                        stale,
                        Term.Tuple(Term.I(2))
                    );
                }
                catch (InvalidOperationException)
                {
                    denied = true;
                }
                EtsFoundationAccess.Require(denied);
                bool privateDenied = false;
                try
                {
                    EtsFoundationAccess.Read(
                        store,
                        context,
                        privateTable,
                        privateSlot
                    );
                }
                catch (InvalidOperationException)
                {
                    privateDenied = true;
                }
                EtsFoundationAccess.Require(privateDenied);
                long publicSlot = EtsFoundationAccess.Store(
                    store,
                    context,
                    publicTable,
                    Term.Tuple(Term.I(2))
                );
                EtsFoundationAccess.Require(EtsFoundationAccess.Read(
                    store,
                    context,
                    publicTable,
                    publicSlot
                ).Equals(Term.Tuple(Term.I(2))));

                return true;
            });
        }
        // The real process completion waited above, not a manual table cleanup call.
        EtsFoundationAccess.Empty(store);
        await reader.Invoke(context =>
        {
            Term replacement = EtsFoundationAccess.Create(
                store,
                context,
                true,
                EtsFoundationNames.Private
            );
            EtsFoundationAccess.Require(!replacement.Equals(stale));
            bool staleRejected = false;
            try
            {
                EtsFoundationAccess.Read(
                    store,
                    context,
                    stale,
                    1
                );
            }
            catch (InvalidOperationException)
            {
                staleRejected = true;
            }
            EtsFoundationAccess.Require(staleRejected);
            EtsFoundationAccess.Invoke(
                store,
                EtsFoundationNames.Destroy,
                context,
                replacement
            );

            return true;
        });
        EtsFoundationAccess.Empty(store);
        await reader.DisposeAsync();
        await runtime.DisposeAsync();
        EtsFoundationAccess.Empty(store, true);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<ReferenceTerm> RejectAfterResourcePrefix(
        object store,
        ProcessContext context,
        Term table,
        Term failure
    )
    {
        ResourceReferenceTerm resource = context.Runtime.ReferenceResources.CreateBinary(new byte[] { 1, 2, 3 });
        bool rejected = false;
        try
        {
            EtsFoundationAccess.Store(
                store,
                context,
                table,
                Term.Tuple(resource, failure)
            );
        }
        catch (NotSupportedException error) when (error.Message == EtsFoundationNames.UnsupportedFunction)
        {
            rejected = true;
        }
        EtsFoundationAccess.Require(rejected);

        return new(resource);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference<ReferenceTerm> Reference, long Slot) StoreResource(object store, ProcessContext context, Term table)
    {
        ResourceReferenceTerm resource = context.Runtime.ReferenceResources.CreateBinary(new byte[] { 1, 2, 3 });
        long slot = EtsFoundationAccess.Store(
            store,
            context,
            table,
            Term.Tuple(resource)
        );

        return (new(resource), slot);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool ReadResource(object lease, ProcessRuntime runtime)
    {
        var tuple = (TupleTerm)EtsFoundationAccess.Invoke(lease, EtsFoundationNames.Materialize, CancellationToken.None)!;
        using var resource = runtime.ReferenceResources.AcquireBinary((ReferenceTerm)tuple.Items[0]);

        return resource is not null && resource.Value.ToArray().SequenceEqual(new byte[] { 1, 2, 3 });
    }

    internal static async Task ResourceRetentionAndReadLease()
    {
        await using var runtime = new ProcessRuntime(1);
        object store = EtsFoundationAccess.Get(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        Term table = await actor.Invoke(context => EtsFoundationAccess.Create(store, context));
        var resource = await actor.Invoke(context => StoreResource(store, context, table));
        EtsFoundationAccess.Collect();
        EtsFoundationAccess.Require(EtsFoundationAccess.Alive(resource.Reference));
        object lease = await actor.Invoke(context => EtsFoundationAccess.Invoke(
            store,
            EtsFoundationNames.AcquireRead,
            context,
            table,
            resource.Slot
        )!);
        await actor.Invoke(context =>
        {
            EtsFoundationAccess.Invoke(
                store,
                EtsFoundationNames.Destroy,
                context,
                table
            );

            return true;
        });
        var snapshot = EtsFoundationAccess.Snapshot(store);
        EtsFoundationAccess.Require((int)snapshot[0]! == 0 && (long)snapshot[3]! == 1 && (long)snapshot[4]! > 0);
        EtsFoundationAccess.Require(ReadResource(lease, runtime));
        ((IDisposable)lease).Dispose();
        EtsFoundationAccess.Empty(store);
        for (int n = 0; n < EtsFoundationNames.CollectionAttempts && EtsFoundationAccess.Alive(resource.Reference); n++) EtsFoundationAccess.Collect();
        EtsFoundationAccess.Require(!EtsFoundationAccess.Alive(resource.Reference));
    }

    internal static async Task CancellationCloseAndHalt()
    {
        await using (var runtime = new ProcessRuntime(1))
        await using (var actor = new RuntimeNodeFoundationHostActor(runtime))
        {
            object store = EtsFoundationAccess.Get(runtime);
            Term table = await actor.Invoke(context => EtsFoundationAccess.Create(store, context));
            var baseline = EtsFoundationAccess.Snapshot(store);
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            bool captureCanceled = false;
            try
            {
                EtsFoundationAccess.CaptureCanceled(
                    store,
                    runtime,
                    Term.Tuple(Term.I(1)),
                    cancellation.Token
                );
            }
            catch (OperationCanceledException)
            {
                captureCanceled = true;
            }
            EtsFoundationAccess.Require(captureCanceled && baseline.Equals(EtsFoundationAccess.Snapshot(store)));
            var resource = await actor.Invoke(context => StoreResource(store, context, table));
            object lease = await actor.Invoke(context => EtsFoundationAccess.Invoke(
                store,
                EtsFoundationNames.AcquireRead,
                context,
                table,
                resource.Slot
            )!);
            var beforeRead = EtsFoundationAccess.Snapshot(store);
            bool readCanceled = false;
            try
            {
                _ = EtsFoundationAccess.Invoke(lease, EtsFoundationNames.Materialize, cancellation.Token);
            }
            catch (OperationCanceledException)
            {
                readCanceled = true;
            }
            EtsFoundationAccess.Require(readCanceled && beforeRead.Equals(EtsFoundationAccess.Snapshot(store)) && ReadResource(lease, runtime));
            Term raceTable = await actor.Invoke(context => EtsFoundationAccess.Create(store, context));
            var raceResource = await actor.Invoke(context => StoreResource(store, context, raceTable));
            object raceLease = await actor.Invoke(context => EtsFoundationAccess.Invoke(
                store,
                EtsFoundationNames.AcquireRead,
                context,
                raceTable,
                raceResource.Slot
            )!);
            await actor.Invoke(context =>
            {
                EtsFoundationAccess.Invoke(
                    store,
                    EtsFoundationNames.Destroy,
                    context,
                    raceTable
                );

                return true;
            });
            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            Task<bool> materialize = Task.Run(async () =>
            {
                await start.Task;
                try
                {
                    return ReadResource(raceLease, runtime);
                }
                catch (ObjectDisposedException)
                {
                    return true;
                }
            });
            Task dispose = Task.Run(async () =>
            {
                await start.Task;
                ((IDisposable)raceLease).Dispose();
            });
            start.SetResult();
            await Task.WhenAll(materialize, dispose).WaitAsync(EtsFoundationNames.Deadline);
            EtsFoundationAccess.Require(await materialize);
            EtsFoundationAccess.Invoke(store, EtsFoundationNames.Close);
            await ((Task)EtsFoundationAccess.Invoke(store, EtsRetirementNames.Drain)!);
            EtsFoundationAccess.Require((bool)EtsFoundationAccess.Snapshot(store)[5]! && (long)EtsFoundationAccess.Snapshot(store)[3]! == 1);
            await actor.Invoke(context =>
            {
                bool blocked = false;
                try
                {
                    EtsFoundationAccess.Create(store, context);
                }
                catch (ObjectDisposedException)
                {
                    blocked = true;
                }
                EtsFoundationAccess.Require(blocked);

                return true;
            });
            EtsFoundationAccess.Require(ReadResource(lease, runtime));
            ((IDisposable)lease).Dispose();
            ((IDisposable)lease).Dispose();
            EtsFoundationAccess.Empty(store, true);
        }
        await using var halted = new ProcessRuntime(1);
        object haltStore = EtsFoundationAccess.Get(halted);
        await using var haltActor = new RuntimeNodeFoundationHostActor(halted);
        await haltActor.Invoke(context =>
        {
            Term table = EtsFoundationAccess.Create(haltStore, context, true);
            EtsFoundationAccess.Store(
                haltStore,
                context,
                table,
                Term.Tuple(Term.I(1))
            );

            return true;
        });
        await halted.RequestHalt(0, new RuntimeHaltOptions(false)).WaitAsync(EtsFoundationNames.Deadline);
        await halted.HaltQuiescence.WaitAsync(EtsFoundationNames.Deadline);
        EtsFoundationAccess.Empty(haltStore, true);
    }
}
