using System.Numerics;
using static Erlang.Term;
using static Erlang.Tests.ProcessReductionSnapshotNames;
using Info = Erlang.ProcessInfoLogicalNames;

namespace Erlang.Tests;

internal static class ProcessReductionSnapshotChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Held, () => HeldActor(terminate: false));
        test(Both, Reciprocal);
        test(Continuous, Running);
        test(Death, () => HeldActor(terminate: true));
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
        if (!condition) throw new InvalidOperationException(Failure);
    }

    private static ValueTask<Term> Query(ProcessContext context, Pid target, Term? keys = null)
        => context.Runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            ProcessInfoNames.Function,
            target,
            keys ?? A(Info.Reductions)
        );

    private static Task Bind(RuntimeNodeFoundationHostActor actor, int lane)
        => actor.InvokeAsync(context => context.Runtime.ChangeSchedulerBinding(context, I(lane)).AsTask());

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static Term Reductions(int count) => Tuple(A(Info.Reductions), I(count));

    private static async Task HeldActor(bool terminate)
    {
        await using var runtime = Create();
        await using var reader = new RuntimeNodeFoundationHostActor(runtime);
        await Bind(reader, Right);
        var deadline = RuntimeNodeFoundationHostActorParameters.Deadline;
        var active = Signal();
        var queued = Signal();
        var stop = Signal();
        using var release = new ManualResetEventSlim();
        var target = runtime.Spawn(async context =>
        {
            await runtime.ChangeSchedulerBinding(context, I(Left));
            await context.ChargeAsync(Initial);
            Require(Reductions(Initial).Equals(await Query(context, context.Self)));
            active.TrySetResult();
            Require(release.Wait(deadline));
            await context.ChargeAsync(Additional);
            if (!terminate)
                await stop.Task.WaitAsync(deadline);

            return Nil.Value;
        });
        try
        {
            await active.Task.WaitAsync(deadline);
            Term keys = List(A(Info.Reductions), A(Info.Priority), A(Info.Reductions));
            Task<Term> query = reader.InvokeAsync(async context =>
            {
                ValueTask<Term> pending = Query(context, target.Pid, keys);
                Require(!pending.IsCompleted);
                queued.TrySetResult();

                return await pending;
            });
            await Task.WhenAny(query, queued.Task).WaitAsync(deadline);
            if (query.IsCompleted) await query;
            Require(queued.Task.IsCompletedSuccessfully && !query.IsCompleted);
            release.Set();
            Term result = await query;
            if (terminate)
                Require(ProcessInfoAtoms.Undefined.Equals(result));
            else
            {
                Term count = Reductions(Initial + Additional);
                Require(List(count, Tuple(A(Info.Priority), A(Info.NormalPriority)), count).Equals(result));
                Require(count.Equals(await reader.InvokeAsync(context => Query(context, target.Pid).AsTask())));
            }
        }
        finally
        {
            release.Set();
            stop.TrySetResult();
            Require(A(ProcessExitReasons.Normal).Equals(await target.Completion.WaitAsync(deadline)));
        }
        Require(ProcessInfoAtoms.Undefined.Equals(await reader.InvokeAsync(context => Query(context, target.Pid).AsTask())));
        runtime.AssertManagedOnly();
    }

    private static async Task Reciprocal()
    {
        await using var runtime = Create();
        await using var first = new RuntimeNodeFoundationHostActor(runtime);
        await using var second = new RuntimeNodeFoundationHostActor(runtime);
        await Bind(first, Left);
        await Bind(second, Right);
        using var both = new Barrier(Lanes);

        async Task<Term> Read(ProcessContext context, Pid other)
        {
            await context.ChargeAsync(Initial);
            Require(both.SignalAndWait(RuntimeNodeFoundationHostActorParameters.Deadline));

            return await Query(context, other);
        }

        for (int iteration = 1; iteration <= Cycles; iteration++)
        {
            Term[] result = await Task.WhenAll(
                first.InvokeAsync(context => Read(context, second.Process.Pid)),
                second.InvokeAsync(context => Read(context, first.Process.Pid))
            );
            Require(result.All(Reductions(Initial * iteration).Equals));
        }
        runtime.AssertManagedOnly();
    }

    private static async Task Running()
    {
        await using var runtime = Create();
        await using var reader = new RuntimeNodeFoundationHostActor(runtime);
        await Bind(reader, Right);
        var active = Signal();
        var stop = Signal();
        var target = runtime.Spawn(async context =>
        {
            await runtime.ChangeSchedulerBinding(context, I(Left));
            active.TrySetResult();
            while (!stop.Task.IsCompleted)
                await context.ReduceAsync();

            return Nil.Value;
        });
        var deadline = RuntimeNodeFoundationHostActorParameters.Deadline;
        try
        {
            await active.Task.WaitAsync(deadline);
            BigInteger previous = 0;
            for (int iteration = 0; iteration < Cycles; iteration++)
            {
                var result = (TupleTerm)await reader.InvokeAsync(context => Query(context, target.Pid).AsTask());
                BigInteger current = ((Integer)result.Items[1]).Value;
                Require(current >= previous && current % ProcessSchedulingLimits.CooperativeSlice == 0);
                previous = current;
            }
            Require(previous > 0);
        }
        finally
        {
            stop.TrySetResult();
            Require(A(ProcessExitReasons.Normal).Equals(await target.Completion.WaitAsync(deadline)));
        }
        runtime.AssertManagedOnly();
    }
}
