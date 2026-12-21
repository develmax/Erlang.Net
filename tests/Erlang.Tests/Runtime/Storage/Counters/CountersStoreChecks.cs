using System.Reflection;
using System.Runtime.ExceptionServices;
using static Erlang.Tests.CountersStoreNames;
using static Erlang.Tests.NativeResourceLifetimeAccess;

namespace Erlang.Tests;

// Storage-domain controls. They do not assert that opaque Erlang dispatch
// already admits a borrowed owned wrapper into these direct store APIs.
internal static class CountersStoreChecks
{
    internal static Task QueueHandoff() => Run(0);

    internal static async Task EtsHandoff()
    {
        await Run(1);
        await Run(1, compressed: true);
        await Run(1, compressed: true, keyIdentity: true);
    }

    internal static Task PersistentHandoff() => Run(2);

    private static Task Run(int route, bool compressed = false, bool keyIdentity = false) => CountersCustodyChecks.Run(async fixture =>
    {
        var failures = new List<Exception>();
        RuntimeNodeFoundationHostActor? sender = null, receiver = null;
        IDisposable? sourceFrame = null, destinationFrame = null, producer = null, transportCarrier = null, returnedCarrier = null;
        Func<Task>? removeStore = null, exerciseStore = null;
        try
        {
            producer = fixture.Lease(CountersCustodyNames.ProducerKind);
            sender = new(fixture.Runtime);
            receiver = new(fixture.Runtime);
            ProcessContext sourceContext = await sender.Ready.WaitAsync(CountersMagicNames.Deadline);
            ProcessContext destinationContext = await receiver.Ready.WaitAsync(CountersMagicNames.Deadline);
            object sourceHeap = Property(sourceContext, CountersMagicNames.Heap);
            object destinationHeap = Property(destinationContext, CountersMagicNames.Heap);
            sourceFrame = (IDisposable)Call(sourceHeap, CountersMagicNames.Enter)!;
            destinationFrame = (IDisposable)Call(destinationHeap, CountersMagicNames.Enter)!;
            int sourceSlot = (int)Call(sourceFrame, CountersMagicNames.Reserve)!;
            int destinationSlot = (int)Call(destinationFrame, CountersMagicNames.Reserve)!;
            Call(
                sourceFrame,
                CountersMagicNames.Set,
                sourceSlot,
                fixture.Reference
            );
            var source = (ReferenceTerm)Call(sourceFrame, CountersMagicNames.Read, sourceSlot)!;
            Term key = Term.A(Key);
            Func<Task<Term>> read;
            if (route == 0)
            {
                // The same authoritative export used by guest send happens
                // before runtime/mailbox gates. Keep its carrier through receive.
                var transported = (ReferenceTerm)Call(
                    sourceHeap,
                    Export,
                    sourceFrame,
                    source
                )!;
                transportCarrier = typeof(ResourceReferenceTerm).GetProperty(HostCarrier, Members)!.GetValue(transported) as IDisposable;
                fixture.Runtime.Send(destinationContext.Self, transported);
                read = () => receiver.InvokeAsync(async context =>
                    (Term)(await context.ReceiveAsync(value => value is ResourceReferenceTerm ? value : null,
                        CountersMagicNames.Deadline))!);
            }
            else if (route == 1)
            {
                object store = EtsFoundationAccess.Get(fixture.Runtime);
                if (compressed)
                {
                    Term table = await sender.Invoke(context => (Term)EtsFoundationAccess.Invoke(
                        store,
                        EtsKeyKernelNames.New,
                        context,
                        Term.A(Key),
                        Term.List(Term.A(EtsCompressedTestNames.Compressed), Term.A(EtsTraversalHostNames.Ordered))
                    )!);
                    removeStore = async () =>
                    {
                        await sender.Invoke(context => EtsFoundationAccess.Invoke(
                            store,
                            EtsKeyKernelNames.DeleteTable,
                            context,
                            table
                        ));
                    };
                    TupleTerm row = keyIdentity
                        ? Term.Tuple(source, key, Term.I(EtsCompressedTestNames.CustodyInitial))
                        : Term.Tuple(key, source, Term.I(EtsCompressedTestNames.CustodyInitial));
                    await sender.InvokeAsync(context => ((ValueTask<Term>)EtsFoundationAccess.Invoke(
                        store,
                        EtsKeyKernelNames.Insert,
                        context,
                        table,
                        row
                    )!).AsTask());
                    Term lookupKey = keyIdentity ? fixture.Reference : key;
                    exerciseStore = async () =>
                    {
                        Term incremented = await sender.InvokeAsync(context => ((ValueTask<Term>)EtsFoundationAccess.Invoke(
                            store,
                            EtsCompressedTestNames.CustodyUpdateCounter,
                            context,
                            table,
                            lookupKey,
                            Term.Tuple(Term.I(EtsCompressedTestNames.CustodyField), Term.I(EtsCompressedTestNames.CustodyIncrement)),
                            false,
                            Nil.Value
                        )!).AsTask());
                        Require(incremented.Equals(Term.I(EtsCompressedTestNames.CustodyIncrement)));
                        Term updated = await sender.InvokeAsync(context => ((ValueTask<Term>)EtsFoundationAccess.Invoke(
                            store,
                            EtsCompressedTestNames.CustodyUpdateElement,
                            context,
                            table,
                            lookupKey,
                            Term.Tuple(Term.I(EtsCompressedTestNames.CustodyField), Term.I(EtsCompressedTestNames.CustodyUpdated)),
                            false,
                            Nil.Value
                        )!).AsTask());
                        Require(updated.Equals(Term.A(ErlangBooleanAtoms.True)));
                        Term next = await sender.Invoke(context => (Term)EtsFoundationAccess.Invoke(
                            store,
                            EtsCompressedTestNames.CustodyTraverse,
                            context,
                            table,
                            lookupKey,
                            true,
                            false,
                            false
                        )!);
                        Require(next.Equals(Term.A(EtsTraversalHostNames.End)));
                        TupleTerm unmatched = keyIdentity
                            ? Term.Tuple(fixture.Reference, key, Term.I(EtsCompressedTestNames.CustodyNonmatch))
                            : Term.Tuple(key, fixture.Reference, Term.I(EtsCompressedTestNames.CustodyNonmatch));
                        Term removed = await sender.InvokeAsync(context => ((ValueTask<Term>)EtsFoundationAccess.Invoke(
                            store,
                            EtsCompressedTestNames.CustodyRemove,
                            context,
                            table,
                            unmatched,
                            false
                        )!).AsTask());
                        Require(removed.Equals(Term.A(ErlangBooleanAtoms.True)));
                        await sender.Invoke(context =>
                        {
                            object?[] arguments = [context, table, Term.A(EtsCompressedTestNames.CustodyData), null];
                            var printed = (Term)EtsFoundationAccess.Invoke(
                                store,
                                EtsCompressedTestNames.CustodyInfo,
                                arguments
                            )!;
                            Require(printed.Equals(Term.A(ErlangBooleanAtoms.True))
                                && arguments[EtsCompressedTestNames.CustodyPrintedArgument] is byte[] { Length: > 0 });

                            return true;
                        });
                    };
                    read = () => receiver.Invoke(context =>
                    {
                        var restoredRow = (TupleTerm)Cons.Items((Term)EtsFoundationAccess.Invoke(
                            store,
                            EtsKeyKernelNames.Lookup,
                            context,
                            table,
                            lookupKey
                        )!).Single();
                        Require(restoredRow.Items[EtsCompressedTestNames.CustodyField - 1]
                            .Equals(Term.I(EtsCompressedTestNames.CustodyUpdated)));

                        return restoredRow.Items[keyIdentity ? 0 : 1];
                    });
                }
                else
                {
                    Term table = await sender.Invoke(context => EtsFoundationAccess.Create(store, context));
                    removeStore = async () =>
                    {
                        await sender.Invoke(context => EtsFoundationAccess.Invoke(
                            store,
                            EtsFoundationNames.Destroy,
                            context,
                            table
                        ));
                    };
                    long slot = await sender.Invoke(context => EtsFoundationAccess.Store(
                        store,
                        context,
                        table,
                        Term.Tuple(key, source)
                    ));
                    read = () => receiver.Invoke(context => ((TupleTerm)EtsFoundationAccess.Read(
                        store,
                        context,
                        table,
                        slot
                    )).Items[1]);
                }
            }
            else
            {
                object store = PersistentTermHostAccess.Store(fixture.Runtime);
                removeStore = async () =>
                {
                    await sender.InvokeAsync(context => ((ValueTask<Term>)PersistentTermHostAccess.Call(
                        store,
                        PersistentTermHostNames.Erase,
                        context,
                        key
                    )!).AsTask());
                };
                await sender.InvokeAsync(context => PersistentTermHostAccess.Put(
                    store,
                    context,
                    key,
                    source
                ));
                read = () => receiver.Invoke(context => (Term)PersistentTermHostAccess.Call(
                    store,
                    PersistentTermHostNames.Get,
                    context,
                    key
                )!);
            }
            fixture.ReleaseProducer();
            producer.Dispose();
            producer = null;
            Call(sourceFrame, CountersMagicNames.Clear, sourceSlot);
            Call(sourceHeap, CountersMagicNames.Collect);
            // The source header is retired BEFORE the destination reads.
            // A store must retain backing plus a valid reconstructable identity,
            // not merely the old source wrapper whose words are now stale.
            if (exerciseStore is not null) await exerciseStore();
            Term restored = await read();
            if (restored is ResourceReferenceTerm restoredReference)
                returnedCarrier = typeof(ResourceReferenceTerm).GetProperty(HostCarrier, Members)!.GetValue(restoredReference) as IDisposable;
            Call(
                destinationFrame,
                CountersMagicNames.Set,
                destinationSlot,
                restored
            );
            var destination = (ReferenceTerm)Call(destinationFrame, CountersMagicNames.Read, destinationSlot)!;
            if (removeStore is not null)
            {
                await removeStore();
                removeStore = null;
            }
            // A public store read can return its own genuine host carrier.
            // The destination root is already published before that custody drops.
            if (!ReferenceEquals(returnedCarrier, transportCarrier))
                returnedCarrier?.Dispose();
            returnedCarrier = null;
            transportCarrier?.Dispose();
            transportCarrier = null;
            ErlangFunction put = Native(fixture.Runtime, Put, 3), get = Native(fixture.Runtime, Get, 2);
            await receiver.InvokeAsync(async context => await put(context, [destination, Term.I(1), Term.I(ExpectedValue)]));
            Term actual = await receiver.InvokeAsync(async context => await get(context, [destination, Term.I(1)]));
            Require(actual.Equals(Term.I(ExpectedValue)));
            Require((bool)Property(fixture.Array, CountersCustodyNames.Allocated));
            Call(destinationFrame, CountersMagicNames.Clear, destinationSlot);
            Call(destinationHeap, CountersMagicNames.Collect);
            await ((Task)Property(fixture.Array, CountersCustodyNames.Retired)).WaitAsync(CountersMagicNames.Deadline);
            Require(!(bool)Property(fixture.Array, CountersCustodyNames.Allocated));
            GC.KeepAlive(source);
            GC.KeepAlive(restored);
            GC.KeepAlive(destination);
            GC.KeepAlive(fixture.Reference);
        }
        catch (Exception error)
        {
            failures.Add(error);
        }
        finally
        {
            if (removeStore is not null)
                try
                {
                    await removeStore();
                }
                catch (Exception error)
                {
                    failures.Add(error);
                }
            if (!ReferenceEquals(returnedCarrier, transportCarrier))
                try
                {
                    returnedCarrier?.Dispose();
                }
                catch (Exception error)
                {
                    failures.Add(error);
                }
            try
            {
                transportCarrier?.Dispose();
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            try
            {
                sourceFrame?.Dispose();
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            try
            {
                destinationFrame?.Dispose();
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
                    await sender.DisposeAsync().AsTask().WaitAsync(CountersMagicNames.Deadline);
                }
                catch (Exception error)
                {
                    failures.Add(error);
                }
            if (receiver is not null)
                try
                {
                    await receiver.DisposeAsync().AsTask().WaitAsync(CountersMagicNames.Deadline);
                }
                catch (Exception error)
                {
                    failures.Add(error);
                }
        }
        if (failures.Count == 1)
            ExceptionDispatchInfo.Capture(failures[0]).Throw();
        if (failures.Count > 1)
            throw new AggregateException(CleanupFailure, failures);
    });

    private static ErlangFunction Native(ProcessRuntime runtime, string function, int arity)
    {
        object?[] arguments = [runtime, GuestModule, function, arity, null];
        Require((bool)typeof(ProcessRuntime).Assembly.GetType(NativeType, true)!.GetMethod(Capture, Members)!.Invoke(null, arguments)!);

        return (ErlangFunction)arguments[4]!;
    }

    private static void Require(bool value)
    {
        if (!value)
            throw new InvalidOperationException(Failure);
    }
}
