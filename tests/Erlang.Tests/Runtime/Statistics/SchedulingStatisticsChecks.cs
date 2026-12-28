using System.Numerics;
using static Erlang.Term;
using static Erlang.Tests.SchedulingStatisticsTestNames;
using Labels = Erlang.RuntimeSchedulingStatisticsNames;
using Priority = Erlang.ProcessPriorityNames;

namespace Erlang.Tests;

internal static class SchedulingStatisticsChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Actions, ActionsAndWindows);
        test(Priorities, PriorityAndMigration);
        test(Lifetime, LifetimeAndReaders);
        test(Ports, PortTurnsOnly);
        test(QueuedPorts, () => PortQueueCounts(registered: true));
        test(DriverControls, () => PortQueueCounts(registered: false));
    }

    private static ProcessRuntime Create() => new(
        ProcessNodeDefaults.Local,
        null,
        ProcessTableParameters.DefaultCapacity,
        null,
        Lanes,
        new ProcessRuntimeOptions { ManagedOnly = true }
    );

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failed);
    }

    private static void Equal(Term actual, Term expected)
    {
        if (!actual.Equals(expected))
            throw new InvalidOperationException($"{Failed} {actual} != {expected}");
    }

    private static ValueTask<Term> Bif(ProcessContext context, string function, params Term[] values)
        => context.Runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            function,
            values
        );

    private static ValueTask<Term> Flag(ProcessContext context, Term value)
        => Bif(
            context,
            SequenceTraceNames.SystemFlag,
            A(RuntimeSystemFlagNames.SchedulingStatistics),
            value
        );

    private static async Task Set(ProcessContext context, string action)
        => Equal(await Flag(context, A(action)), CoreModules.Boolean(true));

    private static ValueTask<Term> Read(ProcessContext context, bool total = false)
        => Bif(context, SequenceTraceNames.SystemInfo, A(total ? Labels.Total : RuntimeSystemFlagNames.SchedulingStatistics));

    private static async Task Yield(ProcessContext context)
        => Equal(await Bif(context, ErlangProcessQueryNames.Yield), CoreModules.Boolean(true));

    private static Term Empty() => List(
        Tuple(A(Labels.Maximum), I(0), I(0)),
        Tuple(A(Labels.High), I(0), I(0)),
        Tuple(A(Labels.Normal), I(0), I(0)),
        Tuple(A(Labels.Low), I(0), I(0)),
        Tuple(A(Labels.Port), I(0), I(0))
    );

    private static (BigInteger Executed, BigInteger Migrated) Counts(Term snapshot, string label)
    {
        TupleTerm row = Cons.Items(snapshot).Cast<TupleTerm>().Single(item => item.Items[0].Equals(A(label)));
        var executed = ((Integer)row.Items[1]).Value;
        var migrated = ((Integer)row.Items[2]).Value;
        Require(executed >= migrated && migrated >= 0);

        return (executed, migrated);
    }

    private static async Task ActionsAndWindows()
    {
        await using var runtime = Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            await Yield(context);
            Equal(await Read(context), Empty());
            Equal(await Read(context, true), Empty());
            await Set(context, Labels.Enable);
            await Set(context, Labels.Enable);
            await Set(context, Labels.Clear);
            await Yield(context);
            foreach (Term value in new Term[] { I(0), CoreModules.Boolean(false), Nil.Value, Tuple(A(Labels.Enable)) })
            {
                try
                {
                    await Flag(context, value);
                    throw new InvalidOperationException(Failed);
                }
                catch (ErlangException error)
                {
                    Equal(error.Reason, A(ErlangErrorReasons.BadArgument));
                }
            }
            await Yield(context);
            await Set(context, Labels.Disable);
            await Set(context, Labels.Disable);
            Term accumulated = await Read(context, true);
            Require(Counts(accumulated, Labels.Normal).Executed >= 2);
            Equal(await Read(context, true), accumulated);
            Equal(await Read(context), accumulated);
            Equal(await Read(context), Empty());
            await Yield(context);
            Equal(await Read(context, true), accumulated);
            Equal(await Read(context), Empty());
            await Set(context, Labels.Enable);
            await Yield(context);
            await Set(context, Labels.Disable);
            Term window = await Read(context);
            Term total = await Read(context, true);
            var old = Counts(accumulated, Labels.Normal);
            var added = Counts(window, Labels.Normal);
            Require(added.Executed > 0);
            Require(Counts(total, Labels.Normal) == (old.Executed + added.Executed, old.Migrated + added.Migrated));
            await Set(context, Labels.Clear);
            Equal(await Read(context, true), Empty());
            Equal(await Read(context), Empty());

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task PriorityAndMigration()
    {
        await using var runtime = Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            ValueTask<Term> Change(string flag, Term value) => Bif(
                context,
                ErlangModuleNames.ProcessFlag,
                A(flag),
                value
            );

            async Task<BigInteger> Switches()
            {
                var result = (TupleTerm)await Bif(context, RuntimeStatisticsNames.Function, A(RuntimeStatisticsNames.ContextSwitches));

                return ((Integer)result.Items[0]).Value;
            }
            Equal(await Change(ProcessSchedulerNames.Binding, I(ProcessSchedulerNames.First)), I(ProcessSchedulerNames.Unbound));
            Equal(await Change(Priority.Flag, A(Priority.Maximum)), A(Priority.Normal));
            BigInteger before = await Switches();
            await Set(context, Labels.Enable);
            await Yield(context);
            Equal(await Change(Priority.Flag, A(Priority.High)), A(Priority.Maximum));
            Equal(await Change(ProcessSchedulerNames.Binding, I(Lanes)), I(ProcessSchedulerNames.First));
            Equal(await Bif(context, SequenceTraceNames.SystemInfo, A(ProcessSchedulerNames.Identity)), I(Lanes));
            await Yield(context);
            Equal(await Change(Priority.Flag, A(Priority.Normal)), A(Priority.High));
            await Yield(context);
            Equal(await Change(Priority.Flag, A(Priority.Low)), A(Priority.Normal));
            await Yield(context);
            await Set(context, Labels.Disable);
            BigInteger after = await Switches();
            Term sample = await Read(context);
            Equal(await Read(context, true), sample);
            BigInteger sum = 0;
            foreach (string label in new[] { Labels.Maximum, Labels.High, Labels.Normal, Labels.Low })
            {
                var (executed, migrated) = Counts(sample, label);
                Require(executed > 0 && migrated == (label == Labels.High ? 1 : 0));
                sum += executed;
            }
            Require(Counts(sample, Labels.Port) == (0, 0));
            Require(after - before == sum);

            // Disabled work on the first lane and a clear both leave the last
            // measured lane intact. The next counted low-priority turn moved.
            Equal(await Change(ProcessSchedulerNames.Binding, I(ProcessSchedulerNames.First)), I(Lanes));
            await Set(context, Labels.Enable);
            await Set(context, Labels.Clear);
            await Yield(context);
            await Set(context, Labels.Disable);
            Require(Counts(await Read(context), Labels.Low).Migrated == 1);

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task LifetimeAndReaders()
    {
        await using var runtime = Create();
        await using var independent = Create();
        await using (var owner = new RuntimeNodeFoundationHostActor(runtime))
            await owner.InvokeAsync(async context =>
            {
                await Set(context, Labels.Enable);

                return true;
            });
        await using var first = new RuntimeNodeFoundationHostActor(runtime);
        await using var second = new RuntimeNodeFoundationHostActor(runtime);
        Term total = await first.InvokeAsync(async context =>
        {
            await Set(context, Labels.Clear);
            await Yield(context);
            await Set(context, Labels.Disable);

            return await Read(context, true);
        });
        Require(Counts(total, Labels.Normal).Executed > 0);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int ready = 0;

        async Task<Term> Request(ProcessContext context)
        {
            if (Interlocked.Increment(ref ready) == Lanes)
                start.TrySetResult();
            await start.Task.WaitAsync(RuntimeNodeFoundationHostActorParameters.Deadline);

            return await Read(context);
        }
        Term[] observations = await Task.WhenAll(first.InvokeAsync(Request), second.InvokeAsync(Request));
        Require(observations.Contains(total) && observations.Contains(Empty()));
        Equal(runtime.Statistics.ReadSchedulingStatistics(true), total);
        Equal(independent.Statistics.ReadSchedulingStatistics(true), Empty());
        runtime.AssertManagedOnly();
        independent.AssertManagedOnly();
    }

    private static async Task PortQueueCounts(bool registered)
    {
        await using var runtime = Create();
        using var owner = runtime.AcquireDriverDispatcher422();
        await using var reader = new RuntimeNodeFoundationHostActor(runtime);
        var deadline = RuntimeNodeFoundationHostActorParameters.Deadline;
        await reader.InvokeAsync(context => runtime.ChangeSchedulerBinding(context, I(ProcessSchedulerNames.First)).AsTask());
        using var timeout = new CancellationTokenSource(deadline);
        while (runtime.TryObserve() is not { Busy: 0, Ready: 0 })
        {
            timeout.Token.ThrowIfCancellationRequested();
            await Task.Yield();
        }

        var entered = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int visits = 0;

        Task Dispatch(Func<Task> body) => registered
            ? runtime.DispatchRegisteredPortTask(owner, () =>
            {
                int previous = ProcessSchedulerNames.Unbound;
                _ = new DriverPortTurn(runtime, ref previous);

                return body();
            })
            : runtime.DispatchDriverPort422(owner, body);

        Task running = Task.CompletedTask;
        Task queued = Task.CompletedTask;
        Task pinned = Task.CompletedTask;
        try
        {
            await reader.InvokeAsync(async context =>
            {
                // Keep the calling actor on lane 1, so the first port uses
                // lane 2 and a second port necessarily waits on lane 1.
                running = Dispatch(() =>
                {
                    entered.TrySetResult(DriverPortDispatchPermit.SelectedLane(runtime));

                    return release.Task;
                });
                Require(entered.Task.Wait(deadline) && entered.Task.Result == Lanes);
                int port = registered ? 1 : 0;
                await QueueCounts(context, 0, port);
                queued = Dispatch(() =>
                {
                    Interlocked.Increment(ref visits);

                    return Task.CompletedTask;
                });
                var batch = runtime.PrepareEtsAllLanes420(_ => Interlocked.Increment(ref visits));
                batch.Publish();
                pinned = batch.Completion;
                await QueueCounts(context, port, port);
                Require(!running.IsCompleted && !queued.IsCompleted && !pinned.IsCompleted && visits == 0);

                return true;
            });
        }
        finally
        {
            release.TrySetResult();
            await Task.WhenAll(running, queued, pinned).WaitAsync(deadline);
        }
        Require(visits == Lanes + 1);
        await reader.InvokeAsync(async context =>
        {
            await QueueCounts(context, 0, 0);

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task QueueCounts(ProcessContext context, int queued, int port)
    {
        ValueTask<Term> Sample(string key) => Bif(context, RuntimeStatisticsNames.Function, A(key));
        Equal(await Sample(RuntimeStatisticsNames.RunQueue), I(queued));
        Equal(await Sample(RuntimeStatisticsNames.RunQueues), Tuple(
            I(queued),
            I(0),
            I(0),
            I(0)
        ));
        Equal(await Sample(RuntimeStatisticsNames.RunQueueLengths), List(I(queued), I(0), I(0)));
        Equal(await Sample(RuntimeStatisticsNames.RunQueueLengthsAll), List(
            I(queued),
            I(0),
            I(0),
            I(0)
        ));
        Equal(await Sample(RuntimeStatisticsNames.TotalRunQueueLengths), I(queued));
        Equal(await Sample(RuntimeStatisticsNames.TotalRunQueueLengthsAll), I(queued));
        Equal(await Sample(RuntimeStatisticsNames.ActiveTasks), List(I(1 + queued), I(port), I(0)));
        Equal(await Sample(RuntimeStatisticsNames.ActiveTasksAll), List(
            I(1 + queued),
            I(port),
            I(0),
            I(0)
        ));
        Equal(await Sample(RuntimeStatisticsNames.TotalActiveTasks), I(1 + queued + port));
        Equal(await Sample(RuntimeStatisticsNames.TotalActiveTasksAll), I(1 + queued + port));
    }

    private static async Task PortTurnsOnly()
    {
        await using var runtime = Create();
        using var owner = runtime.AcquireDriverDispatcher422();
        var statistics = runtime.Statistics;
        var deadline = RuntimeNodeFoundationHostActorParameters.Deadline;
        statistics.ChangeSchedulingStatistics(A(Labels.Enable));
        await runtime.DispatchDriverPort422(owner, () => Task.CompletedTask).WaitAsync(deadline);
        Equal(statistics.ReadSchedulingStatistics(true), Empty());

        int previous = ProcessSchedulerNames.Unbound;
        int migrations = 0;

        Task Dispatch() => runtime.DispatchDriverPort422(
            owner,
            () =>
        {
            int lane = DriverPortDispatchPermit.SelectedLane(runtime);
            if (previous != ProcessSchedulerNames.Unbound && previous != lane)
                migrations++;
            _ = new DriverPortTurn(runtime, ref previous);
            Require(previous == lane);

            return Task.CompletedTask;
        }
        );
        for (int index = 0; index < PortTurns; index++)
            await Dispatch().WaitAsync(deadline);
        statistics.ChangeSchedulingStatistics(A(Labels.Disable));
        Term snapshot = statistics.ReadSchedulingStatistics(false);
        Require(migrations > 0 && Counts(snapshot, Labels.Port) == (PortTurns, migrations));
        Equal(statistics.ReadSchedulingStatistics(false), Empty());
        Equal(statistics.ReadSchedulingStatistics(true), snapshot);
        runtime.AssertManagedOnly();
    }
}
