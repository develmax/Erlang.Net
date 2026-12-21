using System.Numerics;

namespace Erlang.Tests;

internal static class DebugDirtyChecks
{
    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException(DebugDirtyTestNames.Failure);
    }

    private static ValueTask<Term> Call(
        ProcessContext context,
        string route,
        Term operation,
        Term argument
    )
        => route is DebugDirtyTestNames.Cpu or DebugDirtyTestNames.Io
            ? context.Runtime.Modules.Call(
                context,
                DebugDirtyTestNames.Module,
                route,
                operation,
                argument
            )
            : context.Runtime.Modules.Call(
                context,
                DebugDirtyTestNames.Module,
                DebugDirtyTestNames.Dispatch,
                Term.A(route),
                operation,
                argument
            );

    internal static async Task Values()
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(registry => RuntimeBootstrapDebugDirty424.Register(runtime, registry));
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            foreach (string route in new[] { DebugDirtyTestNames.Cpu, DebugDirtyTestNames.Io, DebugDirtyTestNames.Normal })
            {
                Require((await Call(
                    context,
                    route,
                    Term.A("scheduler"),
                    Term.A("type")
                )).Equals(Term.A(route)));
                foreach (int count in new[] { 0, 2, 4, 8, 1000 })
                    Require((await Call(
                        context,
                        route,
                        Term.A("reschedule"),
                        Term.I(count)
                    )).Equals(Term.A("ok")));
                foreach (string reason in new[] { "notsup", "undef", "badarith", "noproc", "system_limit", "badarg" })
                {
                    bool rejected = false;
                    try
                    {
                        await Call(
                            context,
                            route,
                            Term.A("error"),
                            Term.A(reason)
                        );
                    }
                    catch (ErlangException error)
                    {
                        rejected = error.Reason.Equals(Term.A(reason));
                        var frame = (TupleTerm)Cons.Items(error.StackTraceTerm).First();
                        Require(frame.Items[0].Equals(Term.A(DebugDirtyTestNames.Module)));
                        Require(frame.Items[1].Equals(Term.A(route == DebugDirtyTestNames.Normal ? DebugDirtyTestNames.Dispatch : route)));
                    }
                    Require(rejected);
                }
                bool odd = false;
                try
                {
                    await Call(
                        context,
                        route,
                        Term.A("reschedule"),
                        Term.I(9)
                    );
                }
                catch (ErlangException error)
                {
                    var first = (TupleTerm)Cons.Items(error.StackTraceTerm).First();
                    Term expected = route == DebugDirtyTestNames.Normal
                        ? Term.List(Term.A(route), Term.A("reschedule"), Term.I(9))
                        : Term.List(Term.A("reschedule"), Term.I(9));
                    odd = error.Reason.Equals(Term.A("badarg")) && first.Items[2].Equals(expected);
                }
                Require(odd);
                Require((await Call(
                    context,
                    route,
                    Term.A("wait"),
                    new Integer(long.MinValue)
                )).Equals(Term.A("ok")));
                Require((await Call(
                    context,
                    route,
                    Term.A("send"),
                    Term.A("not_a_pid")
                )).Equals(Term.A("ok")));
            }

            return true;
        });
    }

    internal static async Task Copies()
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(registry => RuntimeBootstrapDebugDirty424.Register(runtime, registry));
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            var child = Term.Tuple(Term.I(42), Term.I(43));
            var resource = runtime.ReferenceResources.CreateBinary(new byte[] { 4, 5, 6 });
            Term original = Term.Tuple(
                child,
                child,
                resource,
                new BitString(new byte[128])
            );
            Term[] copies = Cons.Items(await Call(
                context,
                DebugDirtyTestNames.Cpu,
                Term.A("copy"),
                original
            )).ToArray();
            Require(copies.Length == 1000 && copies.All(copy => copy.Equals(original)));
            Require(!ReferenceEquals(copies[0], original) && !ReferenceEquals(copies[0], copies[1]));
            var first = (TupleTerm)copies[0];
            Require(!ReferenceEquals(first.Items[0], first.Items[1]));
            Require(first.Items[2] is ResourceReferenceTerm && !ReferenceEquals(first.Items[2], resource));
            using var lease = runtime.ReferenceResources.AcquireBinary((ReferenceTerm)first.Items[2]);
            Require(lease is not null && lease.Value.Equals(new BitString(new byte[] { 4, 5, 6 })));
            Term deep = Nil.Value;
            for (int index = 0; index < 512; index++) deep = new Cons(Term.I(index), deep);
            Term[] deepCopies = Cons.Items(await Call(
                context,
                DebugDirtyTestNames.Io,
                Term.A("copy"),
                deep
            )).ToArray();
            Require(deepCopies.Length == 1000 && Cons.Items(deepCopies[0]).Count() == 512);
            var external = runtime.Functions.External(runtime, new ExternalFunctionIdentity(
                Term.A(ErlangModuleNames.Module), Term.A(ErlangModuleNames.Self), 0));
            Term[] functions = Cons.Items(await Call(
                context,
                DebugDirtyTestNames.Cpu,
                Term.A("copy"),
                external
            )).ToArray();
            Require(functions.Length == 1000 && functions.All(copy => copy.Equals(external)));
            Require(!ReferenceEquals(functions[0], external) && !ReferenceEquals(functions[0], functions[1]));
            Require((await ((FunctionTerm)functions[0]).Invoke(context, [])).Equals(context.Self));
            var copiedAgain = (FunctionTerm)Cons.Items(await Call(
                context,
                DebugDirtyTestNames.Io,
                Term.A("copy"),
                functions[0]
            )).First();
            Require(!ReferenceEquals(copiedAgain, functions[0]) && copiedAgain.Equals(external));
            Require((await copiedAgain.Invoke(context, [])).Equals(context.Self));

            return true;
        });
    }

    internal static async Task Reschedule()
    {
        await using var runtime = new ProcessRuntime(1);
        await runtime.InitializeModulesAsync(registry => RuntimeBootstrapDebugDirty424.Register(runtime, registry));
        await using var target = new RuntimeNodeFoundationHostActor(runtime);
        await using var blocker = new RuntimeNodeFoundationHostActor(runtime);
        await using var normal = new RuntimeNodeFoundationHostActor(runtime);
        ProcessContext owner = await target.Ready;
        _ = await blocker.Ready;
        _ = await normal.Ready;
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var normalEntered = new ManualResetEventSlim();
        using var normalRelease = new ManualResetEventSlim();
        Task<bool>? held = null, normalHeld = null;
        Task<Term>? work = null;
        try
        {
            held = blocker.InvokeAsync(async context =>
            {
                await DirtyNativeAccess.Schedule(
                    context,
                    DirtyNativeTestNames.Io,
                    [],
                    (_, _) =>
                {
                    entered.Set();
                    Require(release.Wait(DebugDirtyTestNames.Deadline));

                    return Nil.Value;
                }
                );

                return true;
            });
            Require(entered.Wait(DebugDirtyTestNames.Deadline));
            work = target.InvokeAsync(context => Call(
                context,
                DebugDirtyTestNames.Cpu,
                Term.A("reschedule"),
                Term.I(8)
            ).AsTask());
            await DebugDirtyQueueAccess.Until(() => DebugDirtyQueueAccess.QueuedDirty(runtime, owner, "io"));
            Require(!work.IsCompleted);
            normalHeld = normal.InvokeAsync(context =>
            {
                normalEntered.Set();
                Require(normalRelease.Wait(DebugDirtyTestNames.Deadline));

                return Task.FromResult(true);
            });
            Require(normalEntered.Wait(DebugDirtyTestNames.Deadline));
            release.Set();
            await DebugDirtyQueueAccess.Until(() => DebugDirtyQueueAccess.QueuedNormal(runtime, owner));
            Require(!work.IsCompleted && !DebugDirtyQueueAccess.PhysicallyDirty(runtime, owner));
            normalRelease.Set();
            Require((await work).Equals(Term.A("ok")));
            await held;
            await normalHeld;

            entered.Reset();
            release.Reset();
            held = blocker.InvokeAsync(async context =>
            {
                await DirtyNativeAccess.Schedule(
                    context,
                    DirtyNativeTestNames.Cpu,
                    [],
                    (_, _) =>
                {
                    entered.Set();
                    Require(release.Wait(DebugDirtyTestNames.Deadline));

                    return Nil.Value;
                }
                );

                return true;
            });
            Require(entered.Wait(DebugDirtyTestNames.Deadline));
            work = target.InvokeAsync(context => Call(
                context,
                DebugDirtyTestNames.Normal,
                Term.A("reschedule"),
                Term.I(4)
            ).AsTask());
            await DebugDirtyQueueAccess.Until(() => DebugDirtyQueueAccess.QueuedDirty(runtime, owner, "cpu"));
            Require(!work.IsCompleted && !DebugDirtyQueueAccess.PhysicallyDirty(runtime, owner));
            release.Set();
            Require((await work).Equals(Term.A("ok")));
            await held;
        }
        finally
        {
            release.Set();
            normalRelease.Set();
            var cleanup = new List<Task>();
            if (held is not null) cleanup.Add(held);
            if (normalHeld is not null) cleanup.Add(normalHeld);
            if (work is not null) cleanup.Add(work);
            await Task.WhenAll(cleanup);
        }
    }

    internal static async Task Messages()
    {
        await using var runtime = new ProcessRuntime(2);
        await runtime.InitializeModulesAsync(registry => RuntimeBootstrapDebugDirty424.Register(runtime, registry));
        await using var worker = new RuntimeNodeFoundationHostActor(runtime);
        await using var receiver = new RuntimeNodeFoundationHostActor(runtime);
        ProcessContext target = await receiver.Ready, sender = await worker.Ready;
        Require((await worker.InvokeAsync(context => Call(
            context,
            DebugDirtyTestNames.Cpu,
            Term.A("send"),
            target.Self
        ).AsTask())).Equals(Term.A("ok")));
        Term? message = await receiver.InvokeAsync(context => context.Mailbox.ReceiveAsync<Term>(item => item, DebugDirtyTestNames.Deadline, context.Cancellation).AsTask());
        Require(message!.Equals(Term.Tuple(Term.A("ok"), sender.Self)));
        Task<Term> pending = worker.InvokeAsync(context => Call(
            context,
            DebugDirtyTestNames.Io,
            Term.A("ready_wait6_done"),
            target.Self
        ).AsTask());
        Term? ready = await receiver.InvokeAsync(context => context.Mailbox.ReceiveAsync<Term>(item => item, DebugDirtyTestNames.Deadline, context.Cancellation).AsTask());
        Require(ready!.Equals(Term.Tuple(Term.A("ready"), sender.Self)) && !pending.IsCompleted);
        Term? done = await receiver.InvokeAsync(context => context.Mailbox.ReceiveAsync<Term>(item => item, DebugDirtyTestNames.Deadline, context.Cancellation).AsTask());
        Require(done!.Equals(Term.Tuple(Term.A("done"), sender.Self)));
        Require((await pending).Equals(Term.A("ok")));
    }

    internal static async Task Exiting()
    {
        foreach (string route in new[] { DebugDirtyTestNames.Cpu, DebugDirtyTestNames.Io })
            foreach (string operation in new[] { "alive_waitexiting", "alive_waitexitingonly" })
            {
                await using var runtime = new ProcessRuntime(2);
                await runtime.InitializeModulesAsync(registry => RuntimeBootstrapDebugDirty424.Register(runtime, registry));
                await using var worker = new RuntimeNodeFoundationHostActor(runtime);
                await using var receiver = new RuntimeNodeFoundationHostActor(runtime);
                ProcessContext target = await receiver.Ready, owner = await worker.Ready;
                Task<Term> invocation = await worker.Invoke(context => Call(
                    context,
                    route,
                    Term.A(operation),
                    target.Self
                ).AsTask());
                Term? alive = await receiver.InvokeAsync(context => context.Mailbox.ReceiveAsync<Term>(item => item, DebugDirtyTestNames.Deadline, context.Cancellation).AsTask());
                Require(alive!.Equals(Term.Tuple(Term.A("alive"), owner.Self)));
                // Observe the real worker outcome separately from guest cancellation.
                var physical = DebugDirtyQueueAccess.PhysicalWork(runtime, owner);
                await receiver.InvokeAsync(async context => await runtime.Modules.Call(
                    context,
                    ErlangModuleNames.Module,
                    DebugDirtyTestNames.ExitFunction,
                    owner.Self,
                    Term.A(DebugDirtyTestNames.KillSignal)
                ));
                bool canceled = false;
                try
                {
                    await invocation.WaitAsync(DebugDirtyTestNames.Deadline);
                }
                catch (OperationCanceledException)
                {
                    canceled = true;
                }
                Require(canceled);
                Term result = await physical.Outcome.WaitAsync(DebugDirtyTestNames.Deadline);
                await physical.Settled.WaitAsync(DebugDirtyTestNames.Deadline);
                if (operation == "alive_waitexitingonly") Require(result.Equals(Term.A("ok")));
                else
                {
                    var pair = (TupleTerm)result;
                    Require(pair.Items[0].Equals(Term.A("ok")));
                    BigInteger expected = BigInteger.Zero;
                    for (int index = 0; index < 9999; index++) expected = (expected << 64) + 4711;
                    Require(((Integer)pair.Items[1]).Value == expected);
                }
                Require((await worker.Process.Completion.WaitAsync(DebugDirtyTestNames.Deadline)).Equals(Term.A(DebugDirtyTestNames.KilledReason)));
            }
    }

    internal static async Task Binding()
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(registry =>
        {
            RuntimeBootstrapDebugDirty424.Register(runtime, registry);
            RuntimeBootstrapDebugDirty424.Register(runtime, registry);
        });
        Require(DebugDirtyNativeAccess.IsNativeEntry(
            runtime.Modules,
            DebugDirtyTestNames.Module,
            DebugDirtyTestNames.Cpu,
            2
        ));
        Require(DebugDirtyNativeAccess.IsNativeEntry(
            runtime.Modules,
            DebugDirtyTestNames.Module,
            DebugDirtyTestNames.Io,
            2
        ));
        Require(DebugDirtyNativeAccess.IsNativeEntry(
            runtime.Modules,
            DebugDirtyTestNames.Module,
            DebugDirtyTestNames.Dispatch,
            3
        ));
        await using var foreign = new ProcessRuntime();
        await foreign.InitializeModulesAsync(_ => { });
        bool refused = false;
        try
        {
            RuntimeBootstrapDebugDirty424.Register(runtime, foreign.Modules);
        }
        catch (ArgumentException)
        {
            refused = true;
        }
        Require(refused);
    }
}
