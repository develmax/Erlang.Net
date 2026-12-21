using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using Erlang;
namespace Erlang.Tests;

internal static class EtsAllChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(EtsAllTestNames.Failure);
    }

    private static void Install(ProcessRuntime r)
    {
        RuntimeNativePrimitiveProviders.Register(r, r.Modules, RuntimeNativePrimitives.EtsStorageCore);
        RuntimeBootstrapEtsHeir419.Register(r, r.Modules);
        RuntimeBootstrapEtsRename418.Register(r, r.Modules);
        RuntimeBootstrapEtsAll420.Register(r, r.Modules);
    }

    private static ValueTask<Term> Call(
        ProcessRuntime r,
        ProcessContext c,
        string f,
        params Term[] args
    ) => r.Modules.Call(
        c,
        EtsAllTestNames.Ets,
        f,
        args
    );

    private static Task<Term> Bind(RuntimeNodeFoundationHostActor actor, ProcessRuntime r, int lane) => actor.InvokeAsync(async c => await r.Modules.Call(
        c,
        EtsAllTestNames.Erlang,
        EtsAllTestNames.ProcessFlag,
        Term.A(EtsAllTestNames.Scheduler),
        Term.I(lane)
    ));

    private static async Task<List<Term>> Gather(ProcessRuntime r, ProcessContext c)
    {
        var reference = (ReferenceTerm)await Call(r, c, EtsAllTestNames.Request);
        var lists = new List<Term>();
        for (int i = 0; i < r.ActorDispatchCapacity; i++)
        {
            var reply = await c.Mailbox.ReceiveAsync<TupleTerm>(v => v is TupleTerm { Items.Count: 2 } t && t.Items[0].Equals(reference) ? t : null, EtsAllTestNames.Deadline, c.Cancellation);
            Require(reply is not null);
            lists.Add(reply!.Items[1]);
        }
        Require(await c.Mailbox.ReceiveAsync<Term>(v => v is TupleTerm { Items.Count: 2 } t && t.Items[0].Equals(reference) ? v : null, TimeSpan.Zero, c.Cancellation) is null);

        return lists;
    }

    private static Term[] Items(Term value) => Cons.Items(value).ToArray();

    internal static async Task Binding()
    {
        await using var r = new ProcessRuntime(1);
        Require(!r.Modules.HasExport(EtsAllTestNames.Ets, EtsAllTestNames.Request, 0));
        RuntimeBootstrapEtsAll420.Register(r, r.Modules);
        RuntimeBootstrapEtsAll420.Register(r, r.Modules);
        Require(r.Modules.HasExport(EtsAllTestNames.Ets, EtsAllTestNames.Request, 0) && r.Modules.SourceOwner(EtsAllTestNames.Ets, EtsAllTestNames.Request, 0) is null);
        await using var foreign = new ProcessRuntime(1);
        bool rejected = false;
        try
        {
            RuntimeBootstrapEtsAll420.Register(r, foreign.Modules);
        }
        catch (ArgumentException)
        {
            rejected = true;
        }
        Require(rejected && !foreign.Modules.HasExport(EtsAllTestNames.Ets, EtsAllTestNames.Request, 0));
        await using var rollback = new ProcessRuntime(1);
        var sentinel = new InvalidOperationException(EtsAllTestNames.Failure);
        try
        {
            await rollback.InitializeModulesAsync(registry =>
            {
                RuntimeBootstrapEtsAll420.Register(rollback, registry);
                throw sentinel;
            });
        }
        catch (InvalidOperationException e) when (ReferenceEquals(e, sentinel)) { }
        Require(!rollback.Modules.HasExport(EtsAllTestNames.Ets, EtsAllTestNames.Request, 0));
        await using var actor = new RuntimeNodeFoundationHostActor(r);
        Require((await actor.InvokeAsync(async c => await Gather(r, c))).Count == 1);
    }

    internal static async Task Directory()
    {
        await using var r = new ProcessRuntime(EtsAllTestNames.Capacity);
        Install(r);
        await using var first = new RuntimeNodeFoundationHostActor(r);
        await using var second = new RuntimeNodeFoundationHostActor(r);
        await using var observer = new RuntimeNodeFoundationHostActor(r);
        _ = await Bind(first, r, 1);
        _ = await Bind(second, r, 2);
        Term named = await first.InvokeAsync(async c => await Call(
            r,
            c,
            EtsAllTestNames.New,
            Term.A(EtsAllTestNames.First),
            Term.List(Term.A(EtsAllTestNames.Named), Term.A(EtsAllTestNames.Public))
        ));
        Term anonymous = await second.InvokeAsync(async c => await Call(
            r,
            c,
            EtsAllTestNames.New,
            Term.A(EtsAllTestNames.Anon),
            Nil.Value
        ));
        _ = await first.InvokeAsync(async c => await Call(
            r,
            c,
            EtsAllTestNames.Give,
            named,
            second.Process.Pid,
            Nil.Value
        ));
        await second.InvokeAsync(async c =>
      {
          Require(await c.Mailbox.ReceiveAsync<Term>(
              v => v is TupleTerm { Items.Count: 4 } t && t.Items[0].Equals(Term.A(EtsAllTestNames.Transfer)) ? v : null,
              EtsAllTestNames.Deadline,
              c.Cancellation
          ) is not null);

          return true;
      });
        Term renamed = await second.InvokeAsync(async c => await Call(
            r,
            c,
            EtsAllTestNames.Rename,
            named,
            Term.A(EtsAllTestNames.Second)
        ));
        ProcessContext target = await observer.Ready;
        var property = typeof(Mailbox).GetProperty(EtsAllTestNames.Admitted, Members)!;
        var original = (Action<Term, Term?>?)property.GetValue(target.Mailbox);
        int admitted = 0;
        property.SetValue(
            target.Mailbox,
            (Action<Term, Term?>)((message, from) =>
      {
          if (message is TupleTerm { Items.Count: 2 } t && t.Items[0] is ReferenceTerm)
          {
              Require(from is Atom { Name: EtsAllTestNames.SystemSender });
              Interlocked.Increment(ref admitted);
          }
          original?.Invoke(message, from);
      })
        );
        try
        {
            var replies = await observer.InvokeAsync(async c => await Gather(r, c));
            Require(replies.Count == EtsAllTestNames.Capacity && replies.Sum(v => Items(v).Length) == 2);
            Require(replies.Count(v => Items(v).Contains(renamed)) == 1 && replies.Count(v => Items(v).Contains(anonymous)) == 1);
            Require(!replies.Any(v => Items(v).Contains(renamed) && Items(v).Contains(anonymous)));
            await (Task)EtsFoundationAccess.Invoke(EtsFoundationAccess.Get(r), EtsAllTestNames.Drain)!;
            Require(admitted == EtsAllTestNames.Capacity);
            _ = await second.InvokeAsync(async c => await Call(
                r,
                c,
                EtsAllTestNames.Delete,
                renamed
            ));
            _ = await second.InvokeAsync(async c => await Call(
                r,
                c,
                EtsAllTestNames.Delete,
                anonymous
            ));
            Require((await observer.InvokeAsync(async c => await Gather(r, c))).All(v => v is Nil));
        }
        finally
        {
            property.SetValue(target.Mailbox, original);
        }
    }

    internal static async Task Auxiliary()
    {
        await using var r = new ProcessRuntime(EtsAllTestNames.Capacity);
        Install(r);
        RuntimeBootstrapScheduler.Register(r, r.Modules);
        await using var manager = new RuntimeNodeFoundationHostActor(r);
        _ = await Bind(manager, r, 1);
        _ = await manager.InvokeAsync(async c => await r.Modules.Call(
            c,
            EtsAllTestNames.Erlang,
            EtsAllTestNames.SystemFlag,
            Term.A(EtsAllTestNames.SchedulersOnline),
            Term.I(1)
        ));
        Require((await manager.InvokeAsync(async c => await Gather(r, c))).Count == EtsAllTestNames.Capacity);
        _ = await manager.InvokeAsync(async c => await r.Modules.Call(
            c,
            EtsAllTestNames.Erts,
            EtsAllTestNames.WallTime,
            Term.A(EtsAllTestNames.True)
        ));
        object dispatcher = typeof(ProcessRuntime).GetField(EtsAllTestNames.Dispatcher, Members)!.GetValue(r)!;
        var entered = new ConcurrentDictionary<int, byte>();
        using var release = new ManualResetEventSlim();
        object batch = EtsFoundationAccess.Invoke(
            dispatcher,
            EtsAllTestNames.PrepareAux,
            (Action<int>)(identity =>
      {
          entered.TryAdd(identity, 0);
          Require(release.Wait(EtsAllTestNames.Deadline));
          var watch = Stopwatch.StartNew();
          while (watch.ElapsedMilliseconds < EtsAllTestNames.WorkMilliseconds) Thread.SpinWait(64);
      })
        )!;
        Task completion = (Task)batch.GetType().GetProperty(EtsAllTestNames.Completion, Members)!.GetValue(batch)!;
        try
        {
            EtsFoundationAccess.Invoke(batch, EtsAllTestNames.Publish);
            Require(SpinWait.SpinUntil(() => entered.Count == EtsAllTestNames.Capacity, EtsAllTestNames.Deadline));
            var active = r.CaptureManagedSchedulerWallTime();
            Require(active.Enabled && active.Lanes.Count == EtsAllTestNames.Capacity);
            Require(active.Lanes.All(lane => lane.ActiveTicks > 0));
        }
        finally
        {
            release.Set();
            await completion.WaitAsync(EtsAllTestNames.Deadline);
        }
        Require(entered.Keys.Order().SequenceEqual(new[] { 1, 2, 3 }));
    }

    internal static async Task Close()
    {
        var r = new ProcessRuntime(EtsAllTestNames.Capacity);
        Install(r);
        object storage = EtsFoundationAccess.Get(r);
        var actor = new RuntimeNodeFoundationHostActor(r);
        ProcessContext c = await actor.Ready;
        object gate = typeof(ProcessRuntime).GetField(EtsAllTestNames.RuntimeGate, Members)!.GetValue(r)!;
        var property = typeof(Mailbox).GetProperty(EtsAllTestNames.Incoming, Members)!;
        var original = (Action<Term>?)property.GetValue(c.Mailbox);
        using var release = new ManualResetEventSlim();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task? closing = null;
        property.SetValue(
            c.Mailbox,
            (Action<Term>)(value =>
      {
          if (value is TupleTerm { Items.Count: 2 } t && t.Items[0] is ReferenceTerm)
          {
              Require(!Monitor.IsEntered(gate));
              entered.TrySetResult();
              Require(release.Wait(EtsAllTestNames.Deadline));
          }
          original?.Invoke(value);
      })
        );
        try
        {
            _ = await actor.InvokeAsync(async current => await Call(r, current, EtsAllTestNames.Request));
            await entered.Task.WaitAsync(EtsAllTestNames.Deadline);
            using (ExecutionContext.SuppressFlow()) closing = Task.Run(async () => await r.DisposeAsync());
            Require(SpinWait.SpinUntil(() => (bool)EtsFoundationAccess.Snapshot(storage)[5]!, EtsAllTestNames.Deadline));
            Require(!closing.IsCompleted);
            release.Set();
            await closing.WaitAsync(EtsAllTestNames.Deadline);
            EtsFoundationAccess.Empty(storage, true);
            object requests = storage.GetType().GetField(EtsAllTestNames.AllRequests, Members)!.GetValue(storage)!;
            Require((int)requests.GetType().GetProperty(nameof(ICollection.Count))!.GetValue(requests)! == 0);
        }
        finally
        {
            release.Set();
            property.SetValue(c.Mailbox, original);
            if (closing is not null) await closing.WaitAsync(EtsAllTestNames.Deadline);
            await actor.DisposeAsync();
            await r.DisposeAsync();
        }
    }
}
