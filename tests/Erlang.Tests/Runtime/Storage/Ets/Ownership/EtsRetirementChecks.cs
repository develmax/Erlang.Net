using System.Reflection;

namespace Erlang.Tests;

internal static class EtsRetirementChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    private static long Populate(object storage, ProcessContext context, Term table)
    {
        long last = 0;
        for (int index = 0; index < EtsRetirementNames.Rows; index++)
            last = EtsFoundationAccess.Store(
                storage,
                context,
                table,
                Term.Tuple(Term.I(index))
            );

        return last;
    }

    internal static async Task OwnerDown()
    {
        await using var runtime = new ProcessRuntime(1);
        object storage = EtsFoundationAccess.Get(runtime);
        await using var observer = new RuntimeNodeFoundationHostActor(runtime);
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        Term table = await owner.Invoke(context =>
        {
            Term id = EtsFoundationAccess.Create(storage, context, true);
            Populate(storage, context, id);

            return id;
        });
        ReferenceTerm monitor = await observer.Invoke(context => runtime.Monitor(context, owner.Process.Pid));
        Task completed = owner.DisposeAsync().AsTask();
        await observer.InvokeAsync(async context =>
        {
            Term? down = await context.Mailbox.ReceiveAsync<Term>(
                term => term is TupleTerm { Items.Count: 5 } tuple && tuple.Items[0].Equals(Term.A(EtsRetirementNames.Down))
                    && tuple.Items[1].Equals(monitor) ? term : null,
                EtsRetirementNames.Deadline,
                context.Cancellation
            );
            EtsFoundationAccess.Require(down is not null);
            EtsFoundationAccess.Empty(storage);
            EtsFoundationAccess.Require((long)storage.GetType().GetProperty(EtsRetirementNames.Yields, Members)!.GetValue(storage)!
                >= EtsRetirementNames.MinimumYields);
            bool stale = false;
            try
            {
                EtsFoundationAccess.Read(
                    storage,
                    context,
                    table,
                    1
                );
            }
            catch (InvalidOperationException)
            {
                stale = true;
            }
            EtsFoundationAccess.Require(stale);

            return true;
        });
        await completed.WaitAsync(EtsRetirementNames.Deadline);
    }

    internal static async Task SparseAndReader()
    {
        await using var runtime = new ProcessRuntime(1);
        object storage = EtsFoundationAccess.Get(runtime);
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        var held = await owner.Invoke(context =>
        {
            Term table = EtsFoundationAccess.Create(storage, context, true);
            long last = Populate(storage, context, table);
            for (long index = 1; index < last; index++)
                EtsFoundationAccess.Require((bool)EtsFoundationAccess.Invoke(
                    storage,
                    EtsRetirementNames.Remove,
                    context,
                    table,
                    index
                )!);

            return EtsFoundationAccess.Invoke(
                storage,
                EtsFoundationNames.AcquireRead,
                context,
                table,
                last
            )!;
        });
        await owner.DisposeAsync();
        var snapshot = EtsFoundationAccess.Snapshot(storage);
        EtsFoundationAccess.Require((int)snapshot[0]! == 0 && (long)snapshot[3]! == 1);
        Term copy = (Term)EtsFoundationAccess.Invoke(held, EtsFoundationNames.Materialize, CancellationToken.None)!;
        EtsFoundationAccess.Require(copy.Equals(Term.Tuple(Term.I(EtsRetirementNames.Rows - 1))));
        ((IDisposable)held).Dispose();
        EtsFoundationAccess.Empty(storage);
    }

    private static ProcessContext Initializer(ProcessRuntime runtime)
    {
        object gate = typeof(ProcessRuntime).GetField(EtsRetirementNames.Gate, Members)!.GetValue(runtime)!;
        lock (gate)
        {
            var processes = (Dictionary<Pid, ProcessContext>)typeof(ProcessRuntime).GetField(EtsRetirementNames.ProcessMap, Members)!.GetValue(runtime)!;

            return processes[runtime.InitializationPid];
        }
    }

    internal static async Task ExplicitDelete()
    {
        await using var runtime = new ProcessRuntime(1);
        object storage = EtsFoundationAccess.Get(runtime);
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        await using var writer = new RuntimeNodeFoundationHostActor(runtime);
        Term old = await owner.Invoke(context =>
        {
            Term table = EtsFoundationAccess.Create(
                storage,
                context,
                true,
                EtsFoundationNames.Public
            );
            Populate(storage, context, table);

            return table;
        });
        var deletion = await writer.Invoke(context =>
        {
            object gate = typeof(ProcessRuntime).GetField(EtsRetirementNames.Gate, Members)!.GetValue(runtime)!;
            lock (gate)
            {
                Task retired = (Task)EtsFoundationAccess.Invoke(
                    storage,
                    EtsRetirementNames.DeleteAsync,
                    context,
                    old
                )!;
                // Pin the real generation race: the retirement cursor cannot acquire this gate yet.
                Term replacement = EtsFoundationAccess.Create(storage, context, true);
                long slot = EtsFoundationAccess.Store(
                    storage,
                    context,
                    replacement,
                    Term.Tuple(Term.I(1))
                );

                return (Retired: retired, Slot: slot);
            }
        });
        await deletion.Retired.WaitAsync(EtsRetirementNames.Deadline);
        await writer.Invoke(context =>
        {
            Term copy = EtsFoundationAccess.Read(
                storage,
                context,
                Term.A(EtsFoundationNames.Name),
                deletion.Slot
            );
            EtsFoundationAccess.Require(copy.Equals(Term.Tuple(Term.I(1))));

            return true;
        });
    }

    internal static async Task GlobalShutdown()
    {
        foreach (bool halt in new[] { false, true })
        {
            await using var runtime = new ProcessRuntime(1);
            object storage = EtsFoundationAccess.Get(runtime);
            await using var owner = new RuntimeNodeFoundationHostActor(runtime);
            await owner.Invoke(context => Populate(storage, context, EtsFoundationAccess.Create(storage, context, true)));
            if (halt)
            {
                await runtime.RequestHalt(0, new RuntimeHaltOptions(false));
                await runtime.HaltQuiescence.WaitAsync(EtsRetirementNames.Deadline);
            }
            else
                await runtime.DisposeAsync();
            EtsFoundationAccess.Empty(storage, true);
        }
        await using var initialized = new ProcessRuntime(1);
        object initStorage = EtsFoundationAccess.Get(initialized);
        ProcessContext initializer = Initializer(initialized);
        await initialized.InitializeModulesAsync(_ => Populate(initStorage, initializer, EtsFoundationAccess.Create(initStorage, initializer, true)));
        await using var killer = new RuntimeNodeFoundationHostActor(initialized);
        await killer.Invoke(context =>
        {
            initialized.Exit(context, initialized.InitializationPid, Term.A(EtsRetirementNames.Kill));

            return true;
        });
        await initialized.DisposeAsync();
        EtsFoundationAccess.Empty(initStorage, true);
    }
}
