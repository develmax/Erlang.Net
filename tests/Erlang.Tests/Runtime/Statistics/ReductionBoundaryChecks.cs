using static Erlang.Term;
using static Erlang.Tests.ReductionBoundaryTestNames;
using Keys = Erlang.RuntimeStatisticsNames;

namespace Erlang.Tests;

internal static class ReductionBoundaryChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Self, CurrentTurn);
        test(Other, HeldNormal);
        test(Dirty, DirtyWorkers);
        test(Readers, Concurrent);
        test(Budget, CappedBudget);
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

    private static void Equal(Term actual, Term expected)
    {
        if (!actual.Equals(expected))
            throw new InvalidOperationException($"{Failure} {actual} != {expected}");
    }

    private static ValueTask<Term> Read(ProcessContext context, string key)
        => context.Runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            Keys.Function,
            A(key)
        );

    private static ValueTask<Term> ProcessCount(ProcessContext context, Pid pid)
        => context.Runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            ProcessInfoNames.Function,
            pid,
            A(ProcessInfoLogicalNames.Reductions)
        );

    private static Task Bind(RuntimeNodeFoundationHostActor actor, int lane)
        => actor.InvokeAsync(context => context.Runtime.ChangeSchedulerBinding(context, I(lane)).AsTask());

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static async Task CappedBudget()
    {
        await using var runtime = Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            async Task Bump(
                int request,
                int consumed,
                int published,
                int delta
            )
            {
                Equal(
                    await runtime.Modules.Call(
                        context,
                        ErlangModuleNames.Module,
                        ErlangProcessQueryNames.Bump,
                        I(request)
                    ),
                    A(ErlangBooleanAtoms.True)
                );
                Equal(await ProcessCount(context, context.Self), Tuple(A(ProcessInfoLogicalNames.Reductions), I(consumed)));
                Equal(await Read(context, Keys.Reductions), Tuple(I(published), I(delta)));
                Equal(await Read(context, Keys.ExactReductions), Tuple(I(published), I(delta)));
            }

            await Bump(
                PreviousBudget - 1,
                PreviousBudget - 1,
                0,
                0
            );
            await Bump(
                1,
                PreviousBudget,
                0,
                0
            );
            await Bump(
                ContextReds - PreviousBudget - 1,
                ContextReds - 1,
                0,
                0
            );
            await Bump(
                0,
                ContextReds - 1,
                0,
                0
            );
            await Bump(
                ContextReds + 1,
                ContextReds,
                ContextReds,
                ContextReds
            );
            await Bump(
                ContextReds,
                ContextReds * 2,
                ContextReds * 2,
                ContextReds
            );
            await Bump(
                1,
                ContextReds * 2 + 1,
                ContextReds * 2,
                0
            );

            return Nil.Value;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task CurrentTurn()
    {
        await using var runtime = Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            await context.ChargeAsync(First);
            Equal(await ProcessCount(context, context.Self), Tuple(A(ProcessInfoLogicalNames.Reductions), I(First)));
            Equal(await Read(context, Keys.Reductions), Tuple(I(0), I(0)));
            Equal(await Read(context, Keys.ExactReductions), Tuple(I(0), I(0)));
            await context.YieldExecution();
            Equal(await Read(context, Keys.Reductions), Tuple(I(First), I(First)));
            Equal(await Read(context, Keys.Reductions), Tuple(I(First), I(0)));
            Equal(await Read(context, Keys.ExactReductions), Tuple(I(First), I(First)));
            Equal(await ProcessCount(context, context.Self), Tuple(A(ProcessInfoLogicalNames.Reductions), I(First)));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task HeldNormal()
    {
        await using var runtime = Create();
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        await using var peer = new RuntimeNodeFoundationHostActor(runtime);
        await Bind(owner, Left);
        await Bind(peer, Right);
        var entered = Signal();
        var observed = Signal();
        var deadline = RuntimeNodeFoundationHostActorParameters.Deadline;
        using var release = new ManualResetEventSlim();
        Task held = owner.InvokeAsync(async context =>
        {
            await context.ChargeAsync(First);
            entered.TrySetResult();
            Require(release.Wait(deadline));
            await context.ChargeAsync(Second);

            return true;
        });
        Task<Term> exact;
        try
        {
            await entered.Task.WaitAsync(deadline);
            exact = peer.InvokeAsync(async context =>
            {
                // The BIF parks its own implementation turn while the other
                // scheduler drains. No guest schedule-out has occurred here.
                await context.ChargeAsync(First);
                Equal(await Read(context, Keys.Reductions), Tuple(I(0), I(0)));
                ValueTask<Term> sample = Read(context, Keys.ExactReductions);
                Require(!sample.IsCompleted);
                observed.TrySetResult();

                Term result = await sample;
                Equal(result, Tuple(I(First + Second), I(First + Second)));
                Equal(await Read(context, Keys.Reductions), result);
                await context.YieldExecution();
                Equal(await Read(context, Keys.ExactReductions), Tuple(I(First + Second + First), I(First)));

                return result;
            });
            await Task.WhenAny(exact, observed.Task).WaitAsync(deadline);
            if (exact.IsCompleted) await exact;
            Require(observed.Task.IsCompletedSuccessfully && !exact.IsCompleted);
        }
        finally
        {
            release.Set();
        }
        await held;
        Term committed = Tuple(I(First + Second), I(First + Second));
        Equal(await exact, committed);
        Equal(await peer.InvokeAsync(context => Read(context, Keys.Reductions).AsTask()), Tuple(I(First + Second + First), I(First)));
        runtime.AssertManagedOnly();
    }

    private static async Task DirtyWorkers()
    {
        await using var runtime = Create();
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        await using var peer = new RuntimeNodeFoundationHostActor(runtime);
        int total = 0;
        foreach (var kind in new[] { DirtyNativeKind.Cpu, DirtyNativeKind.Io })
        {
            using var release = new ManualResetEventSlim();
            var entered = Signal();
            var deadline = RuntimeNodeFoundationHostActorParameters.Deadline;
            var work = owner.InvokeAsync(context => runtime.ScheduleDirtyNative419(
                context,
                kind,
                Probe,
                Charge,
                [],
                (target, _) =>
                {
                    Require(DirtyNativeThread.Read(target) == kind);
                    var charge = target.ChargeAsync(First);
                    Require(charge.IsCompletedSuccessfully);
                    charge.GetAwaiter().GetResult();
                    entered.TrySetResult();
                    Require(release.Wait(deadline));

                    return Nil.Value;
                }
            ).AsTask());
            try
            {
                await entered.Task.WaitAsync(deadline);
                Equal(await peer.InvokeAsync(context => Read(context, Keys.Reductions).AsTask()), Tuple(I(total), I(0)));
                Equal(await peer.InvokeAsync(context => Read(context, Keys.ExactReductions).AsTask()), Tuple(I(0), I(0)));
            }
            finally
            {
                release.Set();
            }
            await work;
            total += First;
            Equal(await peer.InvokeAsync(context => Read(context, Keys.Reductions).AsTask()), Tuple(I(total), I(First)));
            Equal(await peer.InvokeAsync(context => Read(context, Keys.ExactReductions).AsTask()), Tuple(I(0), I(0)));
            Equal(
                await owner.InvokeAsync(context => ProcessCount(context, context.Self).AsTask()),
                Tuple(A(ProcessInfoLogicalNames.Reductions), I(total))
            );
        }
        runtime.AssertManagedOnly();
    }

    private static async Task Concurrent()
    {
        await using var runtime = Create();
        await using var first = new RuntimeNodeFoundationHostActor(runtime);
        await using var second = new RuntimeNodeFoundationHostActor(runtime);
        await Bind(first, Left);
        await Bind(second, Right);
        for (int iteration = 1; iteration <= Iterations; iteration++)
        {
            var owner = runtime.Spawn(async context =>
            {
                await context.ChargeAsync(First);

                return Nil.Value;
            });
            Equal(await owner.Completion.WaitAsync(RuntimeNodeFoundationHostActorParameters.Deadline), A(ProcessExitReasons.Normal));
            foreach (var key in new[] { Keys.Reductions, Keys.ExactReductions })
            {
                var start = Signal();
                int ready = 0;

                async Task<Term> Sample(ProcessContext context)
                {
                    if (Interlocked.Increment(ref ready) == Lanes) start.TrySetResult();
                    await start.Task.WaitAsync(RuntimeNodeFoundationHostActorParameters.Deadline);

                    return await Read(context, key);
                }
                Term[] samples = await Task.WhenAll(first.InvokeAsync(Sample), second.InvokeAsync(Sample));
                Term total = I(iteration * First);
                Require(samples.Contains(Tuple(total, I(First))) && samples.Contains(Tuple(total, I(0))));
            }
        }
        runtime.AssertManagedOnly();
    }
}
