namespace Erlang.Tests;

internal static class PersistentLifecycleChecks
{
    internal static async Task Whole()
    {
        await Scenario(false, false, false);
        await Scenario(true, false, false);
        await Scenario(false, true, false);
        await Scenario(false, false, true);
    }

    private static ProcessContext Initializer(ProcessRuntime runtime)
    {
        object gate = typeof(ProcessRuntime).GetField(PersistentLifecycleNames.Gate, PersistentLifecycleNames.Members)!.GetValue(runtime)!;
        lock (gate)
        {
            var processes = (Dictionary<Pid, ProcessContext>)typeof(ProcessRuntime)
                .GetField(PersistentLifecycleNames.Processes, PersistentLifecycleNames.Members)!.GetValue(runtime)!;

            return processes[runtime.InitializationPid];
        }
    }

    private static long Payloads(object store)
    {
        object report = PersistentTermHostAccess.Call(store, PersistentTermHostNames.Report)!;

        return (long)report.GetType().GetProperty(PersistentTermHostNames.Payloads)!.GetValue(report)!;
    }

    private static void ClosedAndEmpty(object store, long retained)
    {
        object report = PersistentTermHostAccess.Call(store, PersistentTermHostNames.Report)!;
        PersistentTermHostAccess.Require((bool)report.GetType().GetProperty(PersistentLifecycleNames.Closed)!.GetValue(report)!);
        PersistentTermHostAccess.Require((int)report.GetType().GetProperty(PersistentLifecycleNames.ActivePairs)!.GetValue(report)! == 0);
        PersistentTermHostAccess.Require(Payloads(store) == retained);
        PersistentTermHostAccess.Require(PersistentArenaHostAccess.Number(report, PersistentNativeNames.RetainedTables) == 0
            && PersistentArenaHostAccess.Number(report, PersistentNativeNames.RetainedPairBytes) == 0
            && PersistentArenaHostAccess.Number(report, PersistentNativeNames.RetainedTableBytes) == 0);
    }

    internal static async Task Scenario(bool halt, bool initializerEnded, bool retainOne)
    {
        var runtime = new ProcessRuntime(1);
        RuntimeNodeFoundationHostActor? actor = null;
        object? held = null;
        var failures = new List<Exception>();
        try
        {
            await runtime.InitializeModulesAsync(_ => { });
            ProcessContext initializer = Initializer(runtime);
            object store = PersistentTermHostAccess.Store(runtime);
            actor = new(runtime);
            await actor.InvokeAsync(async context =>
            {
                for (int index = 0; index < PersistentLifecycleNames.Pairs; index++)
                {
                    await PersistentTermHostAccess.Put(
                        store,
                        context,
                        Term.I(index),
                        Term.Tuple(Term.I(index))
                    );
                    if (retainOne && index == 0)
                        held = PersistentTermHostAccess.Call(store, PersistentTermHostNames.Snapshot)!;
                }
                PersistentTermHostAccess.Require(Payloads(store) == PersistentLifecycleNames.Pairs);

                return true;
            });
            Task shutdown;
            if (halt)
            {
                Task selected = runtime.RequestHalt(0, new RuntimeHaltOptions(false));
                shutdown = Task.WhenAll(selected, runtime.HaltQuiescence);
            }
            else if (initializerEnded)
            {
                await actor.Invoke(context =>
                {
                    runtime.Exit(context, runtime.InitializationPid, Term.A(PersistentLifecycleNames.Kill));

                    return true;
                });
                var done = (TaskCompletionSource<Term>)typeof(ProcessContext)
                    .GetProperty(PersistentLifecycleNames.Done, PersistentLifecycleNames.Members)!.GetValue(initializer)!;
                var retirement = (Task)store.GetType().GetField(PersistentLifecycleNames.Retirement,
                    PersistentLifecycleNames.Members)!.GetValue(store)!;
                shutdown = Task.WhenAll(done.Task, actor.Process.Completion, retirement);
            }
            else shutdown = runtime.DisposeAsync().AsTask();
            if (retainOne)
            {
                // Observe the actual lifecycle-installed retirement. Calling Close
                // here would mask a missing lifecycle hook and is forbidden.
                await PersistentNativeChecks.WaitRetained(store, 1);
                PersistentTermHostAccess.Require(!shutdown.IsCompleted);
                var copied = (TupleTerm?[])PersistentTermHostAccess.Call(held!, PersistentTermHostNames.Materialize, CancellationToken.None)!;
                var pair = copied.OfType<TupleTerm>().Single();
                PersistentTermHostAccess.Require(pair.Items[0].Equals(Term.I(0)) && pair.Items[1].Equals(Term.Tuple(Term.I(0))));
                ((IDisposable)held!).Dispose();
                held = null;
            }
            await shutdown.WaitAsync(PersistentLifecycleNames.Deadline);
            ClosedAndEmpty(store, 0);
        }
        catch (Exception failure)
        {
            failures.Add(failure);
        }
        finally
        {
            try
            {
                ((IDisposable?)held)?.Dispose();
            }
            catch (Exception failure)
            {
                failures.Add(failure);
            }
            if (actor is not null)
                try
                {
                    await actor.DisposeAsync();
                }
                catch (Exception failure)
                {
                    failures.Add(failure);
                }
            try
            {
                await runtime.DisposeAsync();
            }
            catch (Exception failure)
            {
                failures.Add(failure);
            }
        }
        if (failures.Count != 0) throw new AggregateException(failures);
    }
}
