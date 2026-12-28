using System.Numerics;
using static Erlang.Term;
using static Erlang.Tests.DirtyCpuOnlineTestNames;
using Dirty = Erlang.DirtyNativeSchedulerNames;
using Multi = Erlang.RuntimeMultiSchedulingNames;
using Stats = Erlang.RuntimeStatisticsNames;

namespace Erlang.Tests;

internal static class DirtyCpuOnlineChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Configuration, Options);
        test(Relative, Proportions);
        test(Concurrent, ConcurrentWrites);
        test(Physical, QueueAdmission);
        test(Paused, PauseAndCount);
        test(Startup, StartFailure);
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static ProcessRuntime Create(int normal, int cpu, int io = 1)
        => new(
            ProcessNodeDefaults.Local,
            null,
            ProcessTableParameters.DefaultCapacity,
            null,
            normal,
            new ProcessRuntimeOptions { ManagedOnly = true, DirtyCpuSchedulerCount = cpu, DirtyIoSchedulerCount = io }
        );

    private static ValueTask<Term> Call(ProcessContext context, string function, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            function,
            arguments
        );

    private static ValueTask<Term> Read(ProcessContext context, string key)
        => Call(context, SequenceTraceNames.SystemInfo, A(key));

    private static ValueTask<Term> Write(ProcessContext context, string key, Term value)
        => Call(
            context,
            SequenceTraceNames.SystemFlag,
            A(key),
            value
        );

    private static async Task Settle(ProcessContext context, int expected)
    {
        using var timer = new CancellationTokenSource(DirtyNativeTestNames.Deadline);
        while (!I(expected).Equals(await Read(context, Dirty.CpuOnline)))
            await Task.Delay(PollMilliseconds, timer.Token);
    }

    private static async Task Invalid(ProcessContext context, Term value)
    {
        try
        {
            await Write(context, Dirty.CpuOnline, value);
        }
        catch (ErlangException error)
        {
            Require(error.ExceptionClass == ErlangExceptionClasses.Error && error.Reason.Equals(A(ErlangErrorReasons.BadArgument)));
            Require(Cons.Items(error.StackTraceTerm).First() is TupleTerm
            { Items: [Atom { Name: ErlangModuleNames.Module }, Atom { Name: SequenceTraceNames.SystemFlag }, var args, _] }
                && args.Equals(List(A(Dirty.CpuOnline), value)));

            return;
        }

        throw new InvalidOperationException(Failure);
    }

    private static async Task Options()
    {
        foreach (int cpu in new[] { -1, 0, 3, int.MaxValue })
        {
            try
            {
                await using var unexpected = Create(2, cpu);
            }
            catch (ArgumentOutOfRangeException error) when (error.ParamName == nameof(ProcessRuntimeOptions.DirtyCpuSchedulerCount))
            {
                continue;
            }

            throw new InvalidOperationException(Failure);
        }
        await using var runtime = new ProcessRuntime(new ProcessRuntimeOptions { ManagedOnly = true });
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Require(I(1).Equals(await Read(context, Dirty.Cpu)));
            Require(I(1).Equals(await Read(context, Dirty.Io)));
            Require(I(1).Equals(await Write(context, Dirty.CpuOnline, I(1))));
            foreach (Term invalid in new Term[] { I(-1), I(0), I(2), Nil.Value, A(Probe), Tuple(I(1)), new Integer(BigInteger.One << WideBit) })
                await Invalid(context, invalid);
            Require(I(1).Equals(await Read(context, Dirty.CpuOnline)));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task ConcurrentWrites()
    {
        await using var runtime = Create(3, 3);
        await using var first = new RuntimeNodeFoundationHostActor(runtime);
        await using var second = new RuntimeNodeFoundationHostActor(runtime);
        for (int round = 0; round < ChangeRounds; round++)
        {
            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var left = Barrier();
            var right = Barrier();

            async Task<Term> Change(ProcessContext context, TaskCompletionSource<int> ready, int value)
            {
                ready.TrySetResult(value);
                await start.Task.WaitAsync(DirtyNativeTestNames.Deadline);

                return await Write(context, Dirty.CpuOnline, I(value));
            }

            var one = first.InvokeAsync(context => Change(context, left, 1));
            var two = second.InvokeAsync(context => Change(context, right, 2));
            await Task.WhenAll(left.Task, right.Task).WaitAsync(DirtyNativeTestNames.Deadline);
            start.TrySetResult();
            Term[] previous = await Task.WhenAll(one, two);
            Term last = await first.InvokeAsync(context => Write(context, Dirty.CpuOnline, I(3)).AsTask());
            Require(previous[0].Equals(I(3)) && previous[1].Equals(I(1)) && last.Equals(I(2)) ||
                previous[1].Equals(I(3)) && previous[0].Equals(I(2)) && last.Equals(I(1)));
        }
        await second.InvokeAsync(async context =>
        {
            await Settle(context, 3);

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Proportions()
    {
        await using var runtime = Create(4, 3);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            async Task Normal(int count, int previous, int dirty)
            {
                Require(I(previous).Equals(await Write(context, ProcessSchedulerNames.Online, I(count))));
                Require(I(count).Equals(await Read(context, ProcessSchedulerNames.Online)));
                Require(I(3).Equals(await Read(context, Dirty.Cpu)));
                await Settle(context, dirty);
            }
            await Normal(4, 4, 2);
            await Normal(1, 4, 1);
            await Invalid(context, I(2));
            await Normal(4, 1, 3);
            Require(I(3).Equals(await Write(context, Dirty.CpuOnline, I(1))));
            await Normal(2, 4, 1);
            await Normal(4, 2, 1);
            Require(I(1).Equals(await Write(context, Dirty.CpuOnline, I(3))));
            await Settle(context, 3);

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static Task<Term> Run(
        RuntimeNodeFoundationHostActor actor,
        DirtyNativeKind kind,
        TaskCompletionSource<int> entered,
        ManualResetEventSlim? release = null
    )
        => actor.InvokeAsync(context => context.Runtime.ScheduleDirtyNative419(
            context,
            kind,
            Probe,
            Body,
            [],
            (owner, _) =>
            {
                Require(DirtyNativeThread.Read(owner) == kind && !RuntimeActorExecutionTurn.IsOwnedBy(owner));
                entered.TrySetResult(Environment.CurrentManagedThreadId);
                if (release is not null)
                    Require(release.Wait(DirtyNativeTestNames.Deadline));

                return Nil.Value;
            }
        ).AsTask());

    private static TaskCompletionSource<int> Barrier() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static async Task QueueAdmission()
    {
        await using var runtime = Create(2, 2);
        await using var controller = new RuntimeNodeFoundationHostActor(runtime);
        await using var first = new RuntimeNodeFoundationHostActor(runtime);
        await using var second = new RuntimeNodeFoundationHostActor(runtime);
        await using var io = new RuntimeNodeFoundationHostActor(runtime);
        using var release = new ManualResetEventSlim();
        try
        {
            var left = Barrier();
            var right = Barrier();
            var a = Run(
                first,
                DirtyNativeKind.Cpu,
                left,
                release
            );
            var b = Run(
                second,
                DirtyNativeKind.Cpu,
                right,
                release
            );
            int[] threads = await Task.WhenAll(left.Task, right.Task).WaitAsync(DirtyNativeTestNames.Deadline);
            Require(threads[0] != threads[1]);
            await controller.InvokeAsync(async context =>
            {
                Require(I(2).Equals(await Write(context, Dirty.CpuOnline, I(1))));
                Require(I(1).Equals(await Write(context, Dirty.CpuOnline, I(1))));
                // The prior request has changed. Both workers are physically running.
                Require(I(2).Equals(await Read(context, Dirty.CpuOnline)));

                return true;
            });
            release.Set();
            await Task.WhenAll(a, b);
            await controller.InvokeAsync(async context =>
            {
                await Settle(context, 1);

                return true;
            });

            release.Reset();
            var held = Barrier();
            var queued = Barrier();
            var active = Run(
                first,
                DirtyNativeKind.Cpu,
                held,
                release
            );
            int sole = await held.Task.WaitAsync(DirtyNativeTestNames.Deadline);
            var waiting = Run(second, DirtyNativeKind.Cpu, queued);
            await controller.InvokeAsync(async context =>
            {
                using var timer = new CancellationTokenSource(DirtyNativeTestNames.Deadline);
                while (true)
                {
                    var counts = Cons.Items(await Call(context, Stats.Function, A(Stats.RunQueueLengthsAll))).ToArray();
                    if (counts[^2].Equals(I(1)))
                        break;
                    await Task.Delay(PollMilliseconds, timer.Token);
                }

                return true;
            });
            var independent = Barrier();
            await Run(io, DirtyNativeKind.Io, independent);
            int ioThread = await independent.Task;
            Require(!threads.Contains(ioThread) && !queued.Task.IsCompleted);
            Require(I(1).Equals(await controller.InvokeAsync(context => Write(context, Dirty.CpuOnline, I(2)).AsTask())));
            int resumed = await queued.Task.WaitAsync(DirtyNativeTestNames.Deadline);
            Require(sole != resumed && threads.Contains(sole) && threads.Contains(resumed));
            release.Set();
            await Task.WhenAll(active, waiting);
        }
        finally
        {
            release.Set();
        }
        runtime.AssertManagedOnly();
    }

    private static async Task PauseAndCount()
    {
        await using var runtime = Create(2, 2, 2);
        await using var controller = new RuntimeNodeFoundationHostActor(runtime);
        await controller.InvokeAsync(async context =>
        {
            Require(A(Multi.Blocked).Equals(await Write(context, Multi.Flag, A(Multi.Block))));
            try
            {
                Require(I(2).Equals(await Write(context, Dirty.CpuOnline, I(1))));
                await Settle(context, 1);
                Require(I(2).Equals(await Read(context, Dirty.Cpu)));
                Require(I(2).Equals(await Read(context, Dirty.Io)));
            }
            finally
            {
                Require(A(Multi.Enabled).Equals(await Write(context, Multi.Flag, A(Multi.Unblock))));
            }
            Require(CoreModules.Boolean(false).Equals(await Write(context, Stats.SchedulerWallTime, CoreModules.Boolean(true))));
            try
            {
                Require(Cons.Items(await Call(context, Stats.Function, A(Stats.SchedulerWallTime))).Count() == 4);
                Require(Cons.Items(await Call(context, Stats.Function, A(Stats.SchedulerWallTimeAll))).Count() == 6);
            }
            finally
            {
                Require(CoreModules.Boolean(true).Equals(await Write(context, Stats.SchedulerWallTime, CoreModules.Boolean(false))));
            }

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task StartFailure()
    {
        foreach (bool beforeStart in new[] { false, true })
        {
            static void FailSecond(string kind, int id)
            {
                if (kind == RuntimeWorkerCreationNames.DirtyCpu && id == 2)
                    throw new InvalidOperationException(Injected);
            }
            var policy = new RuntimeWorkerCreationPolicy(beforeStart ? FailSecond : null, beforeStart ? null : FailSecond, null);
            var pool = new DirtyNativeOwner(
                1,
                null,
                policy,
                2
            );
            try
            {
                await pool.EnsureWallTimeReady(CancellationToken.None).WaitAsync(DirtyNativeTestNames.Deadline);
                throw new InvalidOperationException(Failure);
            }
            catch (InvalidOperationException error) when (error.Message == Injected)
            {
            }
            finally
            {
                try
                {
                    await pool.BeginClose().WaitAsync(DirtyNativeTestNames.Deadline);
                }
                catch (AggregateException errors) when (errors.Flatten().InnerExceptions.All(error => error.Message == Injected))
                {
                }
            }
            var snapshot = pool.PoolSnapshot522();
            Require(snapshot.Closed && snapshot.CpuWorkers == 2 && snapshot.IoWorkers == 1);
            Require(snapshot.Workers.All(worker => worker.Joined && !worker.Alive));
        }
    }
}
