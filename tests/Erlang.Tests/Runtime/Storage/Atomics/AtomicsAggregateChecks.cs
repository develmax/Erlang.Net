using System.Buffers.Binary;
using System.Collections;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using static Erlang.Tests.AtomicsAggregateNames;
using static Erlang.Tests.NativeResourceLifetimeAccess;

namespace Erlang.Tests;

internal static class AtomicsAggregateChecks
{
    internal static Task GetAllLaterAreaFailure() => Run(GetAllRoute);

    internal static Task SnapshotLaterAreaFailure() => Run(SnapshotRoute);

    internal static Task PairsLaterAreaFailure() => Run(PairsRoute);

    private static Task Run(int route) => AtomicsP2aChecks.Run(async fixture =>
    {
        var failures = new List<Exception>();
        RuntimeNodeFoundationHostActor? sender = null, receiver = null;
        IDisposable? frame = null, producer = null, snapshot = null, wrapper = null, probeCarrier = null, transaction = null;
        object? store = null, arena = null;
        bool storedA = false, storedB = false, corrupted = false;
        nint pointer = 0;
        long savedMagic = 0;
        Term? source = null, firstPair = null;
        Term keyA = Term.A(KeyA), keyB = Term.A(KeyB);
        try
        {
            producer = fixture.Lease(AtomicsP2aNames.ProducerKind);
            sender = new(fixture.Runtime);
            receiver = new(fixture.Runtime);
            ProcessContext context = await sender.Ready.WaitAsync(AtomicsMagicNames.Deadline);
            await receiver.Ready.WaitAsync(AtomicsMagicNames.Deadline);
            object heap = Property(context, AtomicsMagicNames.Heap);
            frame = (IDisposable)Call(heap, AtomicsMagicNames.Enter)!;
            int slot = (int)Call(frame, AtomicsMagicNames.Reserve)!;
            Call(
                frame,
                AtomicsMagicNames.Set,
                slot,
                fixture.Reference
            );
            source = (Term)Call(frame, AtomicsMagicNames.Read, slot)!;
            store = PersistentTermHostAccess.Store(fixture.Runtime);
            arena = Field(store, ArenaField);
            object actualStore = store;
            await sender.InvokeAsync(c => PersistentTermHostAccess.Put(
                actualStore,
                c,
                keyA,
                source!
            ));
            storedA = true;
            await sender.InvokeAsync(c => PersistentTermHostAccess.Put(
                actualStore,
                c,
                keyB,
                source!
            ));
            storedB = true;
            snapshot = (IDisposable)PersistentArenaHostAccess.Snapshot(arena);
            object actualSnapshot = snapshot;
            object[] ordered = OrderedAreas(actualSnapshot);
            Check(ordered.Length == 2, failures);
            // A real successful first-area output is observed, then released.
            // The retained snapshot pins BOTH actual native arena blocks.
            firstPair = await receiver.Invoke(_ => (Term)Call(ordered[FirstArea], Materialize, CancellationToken.None)!);
            var first = (ResourceReferenceTerm)((TupleTerm)firstPair).Items[1];
            probeCarrier = (IDisposable?)typeof(ResourceReferenceTerm).GetProperty(HostCarrier, Members)!.GetValue(first);
            Check(probeCarrier is not null && Hosts(fixture.Array) == OneHost, failures);
            probeCarrier?.Dispose();
            probeCarrier = null;
            fixture.ReleaseProducer();
            producer.Dispose();
            producer = null;
            Call(frame, AtomicsMagicNames.Clear, slot);
            Call(heap, AtomicsMagicNames.Collect);
            var secondOwner = (SafeHandle)Field(ordered[SecondArea], PairOwnerField);
            pointer = secondOwner.DangerousGetHandle();
            if (pointer == 0 || secondOwner.IsInvalid)
                throw new InvalidOperationException(Failure);
            savedMagic = Marshal.ReadInt64(pointer, MagicOffset);
            // Exclusive fixture: no store writes or competing materializers
            // exist until this bounded operation completes and bytes restore.
            corrupted = true;
            Marshal.WriteInt64(pointer, MagicOffset, savedMagic ^ CorruptionBit);
            if (route == SnapshotRoute)
                wrapper = (IDisposable)Activator.CreateInstance(
                    typeof(ProcessRuntime).Assembly.GetType(SnapshotType, true)!,
                    Members,
                    null,
                    [actualSnapshot],
                    null
                )!;
            bool rejected = false;
            try
            {
                await receiver.Invoke(c => route switch
                {
                    GetAllRoute => PersistentTermHostAccess.Call(actualStore, PersistentTermHostNames.GetAll, c),
                    SnapshotRoute => Call(wrapper!, Materialize, CancellationToken.None),
                    _ => Call(actualSnapshot, PersistentArenaHostNames.Pairs, CancellationToken.None)
                });
            }
            catch (InvalidDataException)
            {
                rejected = true;
            }
            long after = Hosts(fixture.Array);
            Console.WriteLine(Observation, route, after);
            Check(rejected && after == NoHosts, failures);
            // With the new explicit helper, prove a first output is REALLY
            // tracked before the second-area exception, without a test hook.
            // The old-baseline primary assertions above are unconditional.
            MethodInfo? selected = actualSnapshot.GetType().GetMethod(PairsSelected, Members);
            if (selected is not null)
            {
                transaction = (IDisposable)Activator.CreateInstance(typeof(ProcessRuntime).Assembly.GetType(TransactionType, true)!, true)!;
                bool selectedRejected = false;
                try
                {
                    Call(
                        actualSnapshot,
                        PairsSelected,
                        CancellationToken.None,
                        transaction
                    );
                }
                catch (InvalidDataException)
                {
                    selectedRejected = true;
                }
                Check(
                    selectedRejected && ((ICollection)Field(transaction, TrackedLeasesField)).Count == OneHost
                    && Hosts(fixture.Array) == OneHost,
                    failures
                );
                transaction.Dispose();
                transaction = null;
                Check(Hosts(fixture.Array) == NoHosts, failures);
            }
            Marshal.WriteInt64(pointer, MagicOffset, savedMagic);
            corrupted = false;
            wrapper?.Dispose();
            wrapper = null;
            snapshot.Dispose();
            snapshot = null;
            await sender.InvokeAsync(c => ((ValueTask<Term>)PersistentTermHostAccess.Call(
                actualStore,
                PersistentTermHostNames.Erase,
                c,
                keyA
            )!).AsTask());
            storedA = false;
            await sender.InvokeAsync(c => ((ValueTask<Term>)PersistentTermHostAccess.Call(
                actualStore,
                PersistentTermHostNames.Erase,
                c,
                keyB
            )!).AsTask());
            storedB = false;
            await PersistentArenaHostAccess.Reclaim(arena).WaitAsync(AtomicsMagicNames.Deadline);
            try
            {
                await ((Task)Property(fixture.Array, AtomicsP2aNames.Retired)).WaitAsync(AtomicsMagicNames.Deadline);
                Check(!(bool)Property(fixture.Array, AtomicsP2aNames.Allocated), failures);
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            GC.KeepAlive(source);
            GC.KeepAlive(firstPair);
            GC.KeepAlive(fixture.Reference);
        }
        catch (Exception error)
        {
            failures.Add(error);
        }
        finally
        {
            if (corrupted)
                try
                {
                    Marshal.WriteInt64(pointer, MagicOffset, savedMagic);
                }
                catch (Exception error)
                {
                    failures.Add(error);
                }
            try
            {
                transaction?.Dispose();
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            try
            {
                probeCarrier?.Dispose();
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            try
            {
                wrapper?.Dispose();
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            try
            {
                snapshot?.Dispose();
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            if (sender is not null && store is not null)
            {
                object remaining = store;
                foreach (Term key in new[] { storedA ? keyA : null, storedB ? keyB : null }.OfType<Term>())
                    try
                    {
                        await sender.InvokeAsync(c => ((ValueTask<Term>)PersistentTermHostAccess.Call(
                            remaining,
                            PersistentTermHostNames.Erase,
                            c,
                            key
                        )!).AsTask());
                    }
                    catch (Exception error)
                    {
                        failures.Add(error);
                    }
            }
            if (arena is not null)
                try
                {
                    await PersistentArenaHostAccess.Reclaim(arena).WaitAsync(AtomicsMagicNames.Deadline);
                }
                catch (Exception error)
                {
                    failures.Add(error);
                }
            try
            {
                frame?.Dispose();
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            try
            {
                producer?.Dispose();
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            if (sender is not null)
                try
                {
                    await sender.DisposeAsync().AsTask().WaitAsync(AtomicsMagicNames.Deadline);
                }
                catch (Exception error)
                {
                    failures.Add(error);
                }
            if (receiver is not null)
                try
                {
                    await receiver.DisposeAsync().AsTask().WaitAsync(AtomicsMagicNames.Deadline);
                }
                catch (Exception error)
                {
                    failures.Add(error);
                }
            GC.KeepAlive(source);
            GC.KeepAlive(firstPair);
        }
        if (failures.Count == 1) ExceptionDispatchInfo.Capture(failures[0]).Throw();
        if (failures.Count > 1) throw new AggregateException(CleanupFailure, failures);
    });

    private static object[] OrderedAreas(object snapshot)
    {
        byte[] image = (byte[])Field(snapshot, ImageField);
        Array areas = (Array)Field(snapshot, AreasField);
        Type names = typeof(ProcessRuntime).Assembly.GetType(TableNamesType, true)!;
        int capacityOffset = (int)names.GetField(CapacityOffset, Members)!.GetRawConstantValue()!;
        int capacity = BinaryPrimitives.ReadInt32LittleEndian(image.AsSpan(capacityOffset));
        MethodInfo root = typeof(ProcessRuntime).Assembly.GetType(TableType, true)!.GetMethod(RootIndex, Members)!;

        return Enumerable.Range(0, capacity).Select(slot => (int)root.Invoke(null, [image, slot])!)
            .Where(index => index != 0).Select(index => areas.GetValue(index - 1)!).ToArray();
    }

    private static object Field(object value, string name) => value.GetType().GetField(name, Members)!.GetValue(value)!;

    private static long Hosts(object array)
    {
        lock (Field(array, ArrayGateField))
            return (long)Field(array, HostRootsField);
    }

    private static void Check(bool value, List<Exception> failures)
    {
        if (!value) failures.Add(new InvalidOperationException(Failure));
    }
}
