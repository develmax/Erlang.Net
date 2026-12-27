using static Erlang.Term;
using static Erlang.Tests.SequenceTraceResetTestNames;

namespace Erlang.Tests;

internal static class SequenceTraceResetChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(State, ResetState);
        test(Delivery, QueuePlacements);
        test(Borrow, PhysicalRoots);
        test(InFlight, ReceiveRaces);
        test(Pending, PendingSignals);
    }

    private static ProcessRuntime Create() => new(new ProcessRuntimeOptions { ManagedOnly = true });

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failed);
    }

    private static ValueTask<Term> Call(ProcessContext context, string function, params Term[] arguments) =>
        context.Runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            function,
            arguments
        );

    private static Task<Term> Reset(RuntimeNodeFoundationHostActor actor, Term value) =>
        actor.InvokeAsync(context => Call(
            context,
            SequenceTraceNames.SystemFlag,
            A(RuntimeSystemFlagNames.ResetSequentialTrace),
            value
        ).AsTask());

    private static ValueTask<Term> Field(ProcessContext context, string key) =>
        Call(context, SequenceTraceNames.Info, A(key));

    private static ValueTask<Term> Set(ProcessContext context, string key, Term value) =>
        Call(
            context,
            SequenceTraceNames.Set,
            A(key),
            value
        );

    private static Term TestLabel() => Tuple(A(Label), Term.String(Label), I(LastCount));

    private static async Task<Term> Arm(ProcessContext context)
    {
        await Set(context, SequenceTraceNames.Label, TestLabel());
        await Set(context, SequenceTraceNames.Serial, Tuple(I(LastCount), I(Serial)));

        return await Field(context, SequenceTraceNames.Label);
    }

    private static async Task<bool> Cleared(ProcessContext context)
    {
        Require(await Field(context, SequenceTraceNames.Label) is Nil);
        Require(await Field(context, SequenceTraceNames.Serial) is Nil);
        Require(context.SequentialTrace.Clock == 0 && context.SequentialTrace.LastCount == 0);

        return true;
    }

    private static async Task ResetState()
    {
        await using var runtime = Create();
        await using var independent = Create();
        await using var caller = new RuntimeNodeFoundationHostActor(runtime);
        await using var peer = new RuntimeNodeFoundationHostActor(runtime);
        await using var isolated = new RuntimeNodeFoundationHostActor(independent);
        Term label = await isolated.InvokeAsync(Arm);
        Require(CoreModules.Boolean(false).Equals(await caller.InvokeAsync(context =>
            Call(
                context,
                SequenceTraceNames.SystemFlag,
                A(SequenceTraceNames.SystemTracer),
                peer.Process.Pid
            ).AsTask())));
        foreach (Term ignored in new Term[] { CoreModules.Boolean(true), CoreModules.Boolean(false), Nil.Value,
            I(-1), new Cons(I(1), I(2)), TestLabel(), new MapTerm([]), runtime.MakeReference() })
        {
            Require(label.Equals(await caller.InvokeAsync(Arm)));
            Require(label.Equals(await peer.InvokeAsync(Arm)));
            Require(CoreModules.Boolean(true).Equals(await Reset(caller, ignored)));
            await caller.InvokeAsync(Cleared);
            await peer.InvokeAsync(Cleared);
            await peer.InvokeAsync(async context =>
            {
                Require(I(0).Equals(await Set(context, SequenceTraceNames.Label, I(1))));
                Term token = await Set(context, SequenceTraceNames.Token, Nil.Value);
                Require(Tuple(
                    I(0),
                    I(1),
                    I(0),
                    context.Self,
                    I(0)
                ).Equals(token));

                return true;
            });
        }
        Term tracer = await caller.InvokeAsync(context => Call(context, SequenceTraceNames.SystemInfo, A(SequenceTraceNames.SystemTracer)).AsTask());
        Require(Tuple(A(SequenceTraceNames.SystemTracer), peer.Process.Pid).Equals(tracer));
        Require(label.Equals(await isolated.InvokeAsync(context => Field(context, SequenceTraceNames.Label).AsTask())));
        independent.AssertManagedOnly();
        runtime.AssertManagedOnly();
    }

    private static async Task QueuePlacements()
    {
        foreach (string placement in new[] { ProcessMessageQueueDataNames.OnHeap, ProcessMessageQueueDataNames.OffHeap })
        {
            await using var runtime = Create();
            await using var sender = new RuntimeNodeFoundationHostActor(runtime);
            await using var receiver = new RuntimeNodeFoundationHostActor(runtime);
            Term alias = await receiver.InvokeAsync(async context =>
            {
                await Call(
                    context,
                    InternalProcessNames.Flag,
                    A(ProcessMessageQueueDataNames.Flag),
                    A(placement)
                );
                await Arm(context);

                return await Call(context, ProcessAliasNames.Alias, List(A(ProcessAliasNames.Priority)));
            });
            Term regular = Tuple(A(Message), I(1));
            Term priority = Tuple(A(Message), I(2));
            await sender.InvokeAsync(async context =>
            {
                await Arm(context);
                await Call(
                    context,
                    ErlangBasicBifNames.Send,
                    receiver.Process.Pid,
                    regular
                );
                await Call(
                    context,
                    ErlangBasicBifNames.Send,
                    alias,
                    priority,
                    List(A(ProcessSendOptionNames.Priority))
                );
                await Call(
                    context,
                    ErlangBasicBifNames.Send,
                    context.Self,
                    regular
                );

                return true;
            });
            await Reset(sender, Nil.Value);
            await receiver.InvokeAsync(async context =>
            {
                await Cleared(context);
                await Call(context, InternalGarbageCollectionNames.Function);
                Require(priority.Equals(await context.ReceiveAsync<Term>(value => value, ProcessTraceHostParameters.Timeout)));
                await Cleared(context);
                Require(regular.Equals(await context.ReceiveAsync<Term>(value => value, ProcessTraceHostParameters.Timeout)));
                await Cleared(context);
                Require(CoreModules.Boolean(true).Equals(await Call(context, ProcessAliasNames.Unalias, alias)));

                return true;
            });
            await sender.InvokeAsync(async context =>
            {
                Require(regular.Equals(await context.ReceiveAsync<Term>(value => value, ProcessTraceHostParameters.Timeout)));

                return await Cleared(context);
            });
            runtime.AssertManagedOnly();
        }
    }

    private static async Task PhysicalRoots()
    {
        await using var runtime = Create();
        await using var sender = new RuntimeNodeFoundationHostActor(runtime);
        await using var receiver = new RuntimeNodeFoundationHostActor(runtime);
        await using var controller = new RuntimeNodeFoundationHostActor(runtime);
        Term payload = Tuple(A(Message), Term.String(Message));
        await sender.InvokeAsync(async context =>
        {
            await Arm(context);

            return await Call(
                context,
                ErlangBasicBifNames.Send,
                receiver.Process.Pid,
                payload
            );
        });
        using (var source = await sender.Invoke(context => context.SequentialTrace.BorrowPhysical()))
        using (var claim = await receiver.Invoke(context =>
            context.Mailbox.ClaimMessageQueuePolicyMove(context.TermHeap506, true, new MailboxPolicyScan())))
        {
            Require(source is not null && claim?.Token?.PhysicalTuple is not null);
            await Reset(controller, I(1));
            await sender.Invoke(context => context.TermHeap506.Collect());
            await receiver.Invoke(context => context.TermHeap506.Collect());
            Require(TestLabel().Equals(((TupleTerm)source!.Value).Items[SequenceTraceRootNames.Label]));
            Require(TestLabel().Equals(claim!.Token!.Label));
            Require(payload.Equals(claim.Value));
        }
        Require(await sender.Invoke(context => context.TermHeap506.Collect()) > 0);
        Require(await receiver.Invoke(context => context.TermHeap506.Collect()) > 0);
        await receiver.InvokeAsync(async context =>
        {
            Require(payload.Equals(await context.ReceiveAsync<Term>(value => value, ProcessTraceHostParameters.Timeout)));

            return await Cleared(context);
        });
        runtime.AssertManagedOnly();
    }

    private static async Task ReceiveRaces()
    {
        await using var runtime = Create();
        await using var sender = new RuntimeNodeFoundationHostActor(runtime);
        await using var receiver = new RuntimeNodeFoundationHostActor(runtime);
        Term payload = Tuple(A(Message), I(1));
        await sender.InvokeAsync(async context =>
        {
            await Arm(context);

            return await Call(
                context,
                ErlangBasicBifNames.Send,
                receiver.Process.Pid,
                payload
            );
        });
        await receiver.InvokeAsync(async context =>
        {
            int visits = 0;
            Term? selected = await context.Mailbox.ReceiveSelectingAsync<Term>(
                async value =>
            {
                visits++;
                await Reset(sender, value);
                context.TermHeap506.Collect();

                return value;
            },
                ProcessTraceHostParameters.Timeout,
                context.Cancellation
            );
            Require(visits == 1 && payload.Equals(selected));
            await Cleared(context);

            // Simulate an interrupted trace publication after removal, before token installation.
            long version = context.Mailbox.SequenceResetRevision;
            var stale = new SequenceTraceToken(
                SequenceTraceFlags.Receive,
                TestLabel(),
                Serial,
                sender.Process.Pid,
                LastCount
            );
            await Reset(sender, Nil.Value);
            runtime.SequenceTracing.Received(
                context,
                payload,
                stale,
                false,
                version
            );

            return await Cleared(context);
        });
        runtime.AssertManagedOnly();
    }

    private static async Task PendingSignals()
    {
        await using var runtime = Create();
        await using var controller = new RuntimeNodeFoundationHostActor(runtime);
        await using var receiver = new RuntimeNodeFoundationHostActor(runtime);
        await receiver.InvokeAsync(async context =>
        {
            Term payload = Tuple(A(Message), I(1));
            Term raw = Tuple(
                I(0),
                TestLabel(),
                I(Serial),
                controller.Process.Pid,
                I(LastCount)
            );
            context.Mailbox.SendPendingSnapshot593(
                payload,
                () => false,
                distributionTraceToken: raw,
                prepareBacking: true
            );
            Term deferred = Tuple(A(Message), I(2));
            int releases = 0;
            runtime.QueueDeferredProcessSignal(
                context,
                () => new DeferredMailboxAdmission(deferred),
                () => releases++,
                controller.Process.Pid,
                raw
            );
            using (var claim = context.Mailbox.ClaimPendingBacking())
            {
                Require(claim is not null);
                await Reset(controller, Nil.Value);
                Require(!context.Mailbox.PreparePendingValue(claim!, null, null));
            }
            Require(payload.Equals(await context.ReceiveAsync<Term>(value => value, ProcessTraceHostParameters.Timeout)));
            await Cleared(context);
            Require(deferred.Equals(await context.ReceiveAsync<Term>(value => value, ProcessTraceHostParameters.Timeout)));
            Require(releases == 1);
            await Cleared(context);
            context.Mailbox.SendTraced(payload, null, distributionTraceToken: raw);
            Require(payload.Equals(await context.ReceiveAsync<Term>(value => value, ProcessTraceHostParameters.Timeout)));
            Require(Tuple(A(SequenceTraceNames.Label), TestLabel()).Equals(await Field(context, SequenceTraceNames.Label)));

            return true;
        });
        runtime.AssertManagedOnly();
    }
}
