namespace Erlang.Tests;

internal static class DirtyNativeChecks
{
    internal static async Task Lanes()
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(_ => { });
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            int normal = Environment.CurrentManagedThreadId, cpu = 0, io = 0;
            await DirtyNativeAccess.Schedule(
                context,
                DirtyNativeTestNames.Cpu,
                [],
                (c, _) =>
      {
          cpu = Environment.CurrentManagedThreadId;
          DirtyNativeAccess.Require(cpu != normal && DirtyNativeAccess.Kind(c) == DirtyNativeTestNames.Cpu && !DirtyNativeAccess.NormalTurn(c));
          DirtyNativeAccess.Require(DirtyNativeAccess.NativeSchedulerIdentity(c).Equals(Term.I(0)));
          DirtyNativeAccess.Require(runtime.Modules.Call(
              c,
              DirtyNativeTestNames.Runtime,
              DirtyNativeTestNames.SystemInfo,
              Term.A(DirtyNativeTestNames.SchedulerIdentity)
          ).GetAwaiter().GetResult() is Integer publicIdentity && publicIdentity.Value > 0);

          return Nil.Value;
      }
            );
            await DirtyNativeAccess.Schedule(
                context,
                DirtyNativeTestNames.Io,
                [],
                (c, _) =>
      {
          io = Environment.CurrentManagedThreadId;
          DirtyNativeAccess.Require(io != normal && io != cpu && DirtyNativeAccess.Kind(c) == DirtyNativeTestNames.Io && !DirtyNativeAccess.NormalTurn(c));

          return Nil.Value;
      }
            );
            foreach (string query in DirtyNativeTestNames.Counts)
                DirtyNativeAccess.Require((await runtime.Modules.Call(
                    context,
                    DirtyNativeTestNames.Runtime,
                    DirtyNativeTestNames.SystemInfo,
                    Term.A(query)
                )).Equals(Term.I(1)));
            DirtyNativeAccess.Require(DirtyNativeAccess.Kind(context) == DirtyNativeTestNames.Normal && DirtyNativeAccess.NormalTurn(context));

            return true;
        });
    }

    internal static async Task Cancellation()
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(_ => { });
        await using var held = new RuntimeNodeFoundationHostActor(runtime);
        await using var queued = new RuntimeNodeFoundationHostActor(runtime);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        int ran = 0;
        Task<bool>? first = null;
        Task<Term>? second = null;
        try
        {
            first = held.InvokeAsync(async context =>
         {
             await DirtyNativeAccess.Schedule(
                 context,
                 DirtyNativeTestNames.Cpu,
                 [],
                 (_, _) =>
    {
        entered.Set();
        DirtyNativeAccess.Require(release.Wait(DirtyNativeTestNames.Deadline));

        return Nil.Value;
    }
             );

             return true;
         });
            DirtyNativeAccess.Require(entered.Wait(DirtyNativeTestNames.Deadline));
            ProcessContext q = await queued.Ready;
            second = await queued.Invoke(context => DirtyNativeAccess.Schedule(
                context,
                DirtyNativeTestNames.Cpu,
                [],
                (_, _) =>
         {
             Interlocked.Increment(ref ran);

             return Nil.Value;
         }
            ));
            DirtyNativeAccess.Cancel(q);
            release.Set();
            bool canceled = false;
            try
            {
                await second;
            }
            catch (OperationCanceledException)
            {
                canceled = true;
            }
            await first;
            DirtyNativeAccess.Require(canceled && Volatile.Read(ref ran) == 0);
        }
        finally
        {
            release.Set();
            if (first is not null) await first;
        }
    }

    internal static async Task Close()
    {
        var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(_ => { });
        var actor = new RuntimeNodeFoundationHostActor(runtime);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        Task<bool>? work = null;
        Task? closing = null;
        try
        {
            work = actor.InvokeAsync(async context =>
         {
             await DirtyNativeAccess.Schedule(
                 context,
                 DirtyNativeTestNames.Io,
                 [],
                 (_, _) =>
    {
        entered.Set();
        DirtyNativeAccess.Require(release.Wait(DirtyNativeTestNames.Deadline));

        return Nil.Value;
    }
             );

             return true;
         });
            DirtyNativeAccess.Require(entered.Wait(DirtyNativeTestNames.Deadline));
            ProcessContext owner = await actor.Ready;
            var physical = DebugDirtyQueueAccess.PhysicalWork(runtime, owner);
            closing = runtime.DisposeAsync().AsTask();
            DirtyNativeAccess.Require(!closing.IsCompleted && !actor.Process.Completion.IsCompleted);
            release.Set();
            await closing.WaitAsync(DirtyNativeTestNames.Deadline);
            DirtyNativeAccess.Require((await physical.Outcome).Equals(Nil.Value));
            await physical.Settled;
            await RequireGuestCancellation(work, owner);
            object state = DirtyNativeAccess.Snapshot(runtime);
            DirtyNativeAccess.Require(DirtyNativeAccess.Field<bool>(state, DirtyNativeTestNames.Joined) && !DirtyNativeAccess.Field<bool>(state, DirtyNativeTestNames.CpuAlive) && !DirtyNativeAccess.Field<bool>(state, DirtyNativeTestNames.IoAlive) && DirtyNativeAccess.Field<int>(state, DirtyNativeTestNames.Pending) == 0 && DirtyNativeAccess.Field<int>(state, DirtyNativeTestNames.Running) == 0);
        }
        finally
        {
            release.Set();
            if (closing is not null) await closing;
            await runtime.DisposeAsync();
        }
    }

    internal static async Task Shutdown()
    {
        await ShutdownScenario(true);
        await ShutdownScenario(false);
    }

    private static async Task ShutdownScenario(bool halt)
    {
        var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(_ => { });
        var actor = new RuntimeNodeFoundationHostActor(runtime);
        var killer = new RuntimeNodeFoundationHostActor(runtime);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        Task<bool>? work = null;
        Task? closing = null;
        try
        {
            work = actor.InvokeAsync(async context =>
         {
             await DirtyNativeAccess.Schedule(
                 context,
                 DirtyNativeTestNames.Cpu,
                 [],
                 (_, _) =>
    {
        entered.Set();
        DirtyNativeAccess.Require(release.Wait(DirtyNativeTestNames.Deadline));

        return Nil.Value;
    }
             );

             return true;
         });
            DirtyNativeAccess.Require(entered.Wait(DirtyNativeTestNames.Deadline));
            ProcessContext owner = await actor.Ready;
            var physical = DebugDirtyQueueAccess.PhysicalWork(runtime, owner);
            if (halt) closing = Task.WhenAll(runtime.RequestImmediateHalt(0), runtime.HaltQuiescence);
            else
            {
                await killer.Invoke(context =>
            {
                runtime.Exit(context, runtime.InitializationPid, Term.A(DirtyNativeTestNames.Kill));

                return true;
            });
                closing = runtime.DisposeAsync().AsTask();
            }
            object state = DirtyNativeAccess.Snapshot(runtime);
            DirtyNativeAccess.Require(DirtyNativeAccess.Field<bool>(state, DirtyNativeTestNames.Closed) && !closing.IsCompleted && !actor.Process.Completion.IsCompleted);
            release.Set();
            await closing.WaitAsync(DirtyNativeTestNames.Deadline);
            DirtyNativeAccess.Require((await physical.Outcome).Equals(Nil.Value));
            await physical.Settled;
            await RequireGuestCancellation(work, owner);
            state = DirtyNativeAccess.Snapshot(runtime);
            DirtyNativeAccess.Require(DirtyNativeAccess.Field<bool>(state, DirtyNativeTestNames.Joined) && !DirtyNativeAccess.Field<bool>(state, DirtyNativeTestNames.CpuAlive) && !DirtyNativeAccess.Field<bool>(state, DirtyNativeTestNames.IoAlive));
        }
        finally
        {
            release.Set();
            if (closing is not null) await closing;
            await runtime.DisposeAsync();
        }
    }

    private static async Task RequireGuestCancellation(Task work, ProcessContext owner)
    {
        bool canceled = false;
        try
        {
            await work;
        }
        catch (OperationCanceledException)
        {
            canceled = true;
        }
        DirtyNativeAccess.Require(canceled && owner.Cancellation.IsCancellationRequested);
    }

    internal static async Task Roots()
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(_ => { });
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        var weak = await actor.InvokeAsync(async context =>
      {
          var created = DirtyNativeAccess.CreateWeakWork(context);
          await created.Work;

          return (created.Argument, created.Ambient);
      });
        // A subsequent turn ensures the previous command/result continuation has left
        // the actor dispatcher before checking the permanently idle native worker.
        await actor.Invoke(_ => true);
        for (int i = 0; i < 8; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            await Task.Yield();
        }
        DirtyNativeAccess.Require(!weak.Argument.TryGetTarget(out _) && !weak.Ambient.TryGetTarget(out _));
    }
}
