namespace Erlang.Tests;

internal static class PersistentTermHostChecks
{
    internal static async Task ExactValues()
    {
        await using var runtime = new ProcessRuntime(1);
        object store = PersistentTermHostAccess.Store(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        try
        {
            await actor.InvokeAsync(async context =>
            {
                Term key = Term.A(PersistentTermHostNames.Key);
                Term shared = Term.Tuple(Term.A(PersistentTermHostNames.Shared), new BitString(new byte[] { 4, 0, 8 }));
                var value = Term.Tuple(shared, shared);
                await PersistentTermHostAccess.Put(
                    store,
                    context,
                    key,
                    value
                );
                var restored = (TupleTerm)PersistentTermHostAccess.Call(
                    store,
                    PersistentTermHostNames.Get,
                    context,
                    key
                )!;
                PersistentTermHostAccess.Require(restored.Equals(value) && !ReferenceEquals(restored, value)
                    && ReferenceEquals(restored.Items[0], restored.Items[1]));
                await PersistentTermHostAccess.Put(
                    store,
                    context,
                    key,
                    value,
                    true
                );
                bool conflict = false;
                try
                {
                    await PersistentTermHostAccess.Put(
                        store,
                        context,
                        key,
                        Term.I(9),
                        true
                    );
                }
                catch (ErlangException error) when (error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
                {
                    conflict = true;
                }
                PersistentTermHostAccess.Require(conflict);
                await PersistentTermHostAccess.Put(
                    store,
                    context,
                    Term.I(1),
                    Term.I(11)
                );
                await PersistentTermHostAccess.Put(
                    store,
                    context,
                    new FloatTerm(1),
                    Term.I(22)
                );
                PersistentTermHostAccess.Require(((Term)PersistentTermHostAccess.Call(
                    store,
                    PersistentTermHostNames.Get,
                    context,
                    Term.I(1)
                )!).Equals(Term.I(11)));
                PersistentTermHostAccess.Require(((Term)PersistentTermHostAccess.Call(
                    store,
                    PersistentTermHostNames.Get,
                    context,
                    new FloatTerm(1)
                )!).Equals(Term.I(22)));
                Term fallback = Term.Tuple(Term.I(44));
                PersistentTermHostAccess.Require(ReferenceEquals(fallback, PersistentTermHostAccess.Call(
                    store,
                    PersistentTermHostNames.Get,
                    context,
                    Term.I(404),
                    fallback
                )));
                await ((ValueTask<Term>)PersistentTermHostAccess.Call(
                    store,
                    PersistentTermHostNames.Erase,
                    context,
                    key
                )!);
                PersistentTermHostAccess.Require(restored.Equals(value));

                return true;
            });
        }
        finally
        {
            await (Task)PersistentTermHostAccess.Call(store, PersistentTermHostNames.Close)!;
        }
    }

    internal static async Task ProcessIndependentAndAtomicNew()
    {
        await using var runtime = new ProcessRuntime();
        object store = PersistentTermHostAccess.Store(runtime);
        var writer = new RuntimeNodeFoundationHostActor(runtime);
        var readers = new[] { new RuntimeNodeFoundationHostActor(runtime), new RuntimeNodeFoundationHostActor(runtime) };
        try
        {
            await writer.InvokeAsync(context => PersistentTermHostAccess.Put(
                store,
                context,
                Term.I(1),
                Term.Tuple(Term.I(408))
            ));
            await writer.DisposeAsync();
            await readers[0].Invoke(context =>
            {
                PersistentTermHostAccess.Require(((Term)PersistentTermHostAccess.Call(
                    store,
                    PersistentTermHostNames.Get,
                    context,
                    Term.I(1)
                )!).Equals(Term.Tuple(Term.I(408))));

                return true;
            });
            await Task.WhenAll(readers.Select(actor => actor.InvokeAsync(context =>
                PersistentTermHostAccess.Put(
                    store,
                    context,
                    Term.I(2),
                    Term.Tuple(Term.I(1)),
                    true
                ))));
            await readers[1].Invoke(context =>
            {
                PersistentTermHostAccess.Require(((Term)PersistentTermHostAccess.Call(
                    store,
                    PersistentTermHostNames.Get,
                    context,
                    Term.I(2)
                )!).Equals(Term.Tuple(Term.I(1))));

                return true;
            });
        }
        finally
        {
            var failures = new List<Exception>();
            try
            {
                await writer.DisposeAsync();
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            foreach (var actor in readers)
            {
                try
                {
                    await actor.DisposeAsync();
                }
                catch (Exception error)
                {
                    failures.Add(error);
                }
            }
            try
            {
                await (Task)PersistentTermHostAccess.Call(store, PersistentTermHostNames.Close)!;
            }
            catch (Exception error)
            {
                failures.Add(error);
            }
            if (failures.Count != 0) throw new AggregateException(failures);
        }
    }

    internal static async Task RetiredReaderAndClose()
    {
        await using var runtime = new ProcessRuntime(1);
        object store = PersistentTermHostAccess.Store(runtime);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        object? held = null;
        try
        {
            await actor.InvokeAsync(async context =>
            {
                await PersistentTermHostAccess.Put(
                    store,
                    context,
                    Term.I(1),
                    Term.Tuple(Term.I(408))
                );
                held = PersistentTermHostAccess.Call(store, PersistentTermHostNames.Snapshot)!;
                await ((ValueTask<Term>)PersistentTermHostAccess.Call(
                    store,
                    PersistentTermHostNames.Erase,
                    context,
                    Term.I(1)
                )!);

                return true;
            });
            await (Task)PersistentTermHostAccess.Call(store, PersistentTermHostNames.Close)!;
            object before = PersistentTermHostAccess.Call(store, PersistentTermHostNames.Report)!;
            PersistentTermHostAccess.Require((long)before.GetType().GetProperty(PersistentTermHostNames.Payloads)!.GetValue(before)! == 1);
            var materialized = (TupleTerm?[])PersistentTermHostAccess.Call(held!, PersistentTermHostNames.Materialize, CancellationToken.None)!;
            PersistentTermHostAccess.Require(materialized.OfType<TupleTerm>().Single().Items[1].Equals(Term.Tuple(Term.I(408))));
            ((IDisposable)held!).Dispose();
            held = null;
            object after = PersistentTermHostAccess.Call(store, PersistentTermHostNames.Report)!;
            PersistentTermHostAccess.Require((long)after.GetType().GetProperty(PersistentTermHostNames.Payloads)!.GetValue(after)! == 0);
        }
        finally
        {
            ((IDisposable?)held)?.Dispose();
            await (Task)PersistentTermHostAccess.Call(store, PersistentTermHostNames.Close)!;
        }
    }
}
