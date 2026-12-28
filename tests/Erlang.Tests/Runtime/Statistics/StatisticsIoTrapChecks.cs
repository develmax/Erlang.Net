using static Erlang.Term;
using static Erlang.Tests.StatisticsIoTrapTestNames;
using Trace = Erlang.ProcessTraceNames;
using Stats = Erlang.RuntimeStatisticsNames;
using Ram = Erlang.RamFileDriverProtocol;

namespace Erlang.Tests;

internal static class StatisticsIoTrapChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Managed, () => WorkerReplies(strict: true));
        test(Mixed, () => WorkerReplies(strict: false));
        test(Foreign, OtherMessages);
        test(Cancellation, ExitDuringGather);
    }

    private static ProcessRuntime Create(bool strict) => new(
        ProcessNodeDefaults.Local,
        null,
        ProcessTableParameters.DefaultCapacity,
        null,
        Workers,
        new ProcessRuntimeOptions { ManagedOnly = strict }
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

    private static ValueTask<Term> Bif(ProcessContext context, string function, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            function,
            arguments
        );

    private static ValueTask<Term> Statistics(ProcessContext caller)
        => Bif(caller, Stats.Function, A(Stats.Io));

    private static Term Bytes(int input, int output)
        => Tuple(Tuple(A(RuntimeStatisticsIoNames.Input), I(input)), Tuple(A(RuntimeStatisticsIoNames.Output), I(output)));

    private static async Task<Term> Receive(ProcessContext context)
        => await context.ReceiveAsync<Term>(m => m, RuntimeNodeFoundationHostActorParameters.Deadline)
            ?? throw new TimeoutException(Failure);

    private static async Task WorkerReplies(bool strict)
    {
        await using var runtime = Create(strict);
        await runtime.InitializeModulesAsync(registry => RuntimeBootstrapFileSystem.Register(runtime, registry));
        await using var listener = new RuntimeNodeFoundationHostActor(runtime);
        await using var reader = new RuntimeNodeFoundationHostActor(runtime);
        await reader.InvokeAsync(async context =>
        {
            async Task Sample(int input, int output)
            {
                Equal(
                    await Bif(
                        context,
                        Trace.Configure,
                        context.Self,
                        CoreModules.Boolean(true),
                        List(A(Trace.Receive), Tuple(A(Trace.Tracer), listener.Process.Pid))
                    ),
                    I(1)
                );
                Equal(await Statistics(context), Bytes(input, output));
                Equal(await Bif(
                    context,
                    Trace.Configure,
                    context.Self,
                    CoreModules.Boolean(false),
                    List(A(Trace.Receive))
                ), I(1));
            }
            await runtime.ChangeSchedulerBinding(context, I(First));
            await Sample(0, 0);
            Term port = await Bif(
                context,
                PortNames.Open,
                Tuple(A(PortNames.Spawn), A(Ram.Name)),
                List(A(PortNames.Binary))
            );

            async Task Command(BitString packet)
            {
                Equal(await Bif(
                    context,
                    PortNames.Command,
                    port,
                    packet
                ), CoreModules.Boolean(true));
                var response = (TupleTerm)await Receive(context);
                Equal(response.Items[0], port);
                Equal(((TupleTerm)response.Items[1]).Items[0], A(PortNames.Data));
            }

            await Command(new BitString(Open.ToArray()));
            await Sample(Ram.ResponseHeaderBytes, Open.Length);
            await runtime.ChangeSchedulerBinding(context, I(Second));
            await Command(new BitString(Read.ToArray()));
            await Sample(Open.Length + Read.Length, Open.Length + Read.Length);
            Equal(await Bif(context, PortNames.Close, port), CoreModules.Boolean(true));
            await Sample(Open.Length + Read.Length, Open.Length + Read.Length);
            Require(context.Mailbox.Count == 0);

            return true;
        });
        await listener.InvokeAsync(async context =>
        {
            Term barrier = await Bif(context, Trace.Delivered, reader.Process.Pid);
            var seen = new HashSet<Term>();

            async Task Check(
                int firstInput,
                int firstOutput,
                int secondInput,
                int secondOutput
            )
            {
                var rows = new Dictionary<Term, Term>();
                Term? reference = null;
                for (int index = 0; index < Workers; index++)
                {
                    var message = (TupleTerm)await Receive(context);
                    Require(message.Items.Count == TraceFields);
                    var payload = (TupleTerm)message.Items[3];
                    Equal(message, Tuple(
                        A(Trace.Message),
                        reader.Process.Pid,
                        A(Trace.Receive),
                        payload
                    ));
                    Require(payload.Items.Count == ReplyFields && payload.Items[0] is ReferenceTerm);
                    reference ??= payload.Items[0];
                    Equal(payload.Items[0], reference);
                    rows.Add(payload.Items[1], Tuple(payload.Items[2], payload.Items[3]));
                }
                Require(seen.Add(reference!));
                Equal(rows[I(First)], Tuple(I(firstInput), I(firstOutput)));
                Equal(rows[I(Second)], Tuple(I(secondInput), I(secondOutput)));
            }
            await Check(
                0,
                0,
                0,
                0
            );
            await Check(
                Ram.ResponseHeaderBytes,
                Open.Length,
                0,
                0
            );
            await Check(
                Ram.ResponseHeaderBytes,
                Open.Length,
                Open.Length,
                Read.Length
            );
            await Check(
                Ram.ResponseHeaderBytes,
                Open.Length,
                Open.Length,
                Read.Length
            );
            Equal(await Receive(context), Tuple(A(Trace.Delivered), reader.Process.Pid, barrier));
            Require(context.Mailbox.Count == 0);

            return true;
        });
        if (strict) runtime.AssertManagedOnly();
    }

    private static async Task OtherMessages()
    {
        await using var runtime = Create(true);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            await runtime.ChangeSchedulerBinding(context, I(First));
            Term stale = Tuple(
                runtime.MakeReference(),
                I(First),
                I(ForeignCount),
                I(ForeignCount)
            );
            Equal(await Bif(
                context,
                SequenceTraceNames.Send,
                context.Self,
                stale
            ), stale);
            Equal(await runtime.ChangeSchedulersOnline(context, I(First)), I(Workers));
            Equal(await Statistics(context), Bytes(0, 0));
            Equal(await runtime.ChangeSchedulersOnline(context, I(Workers)), I(First));
            Equal(await Statistics(context), Bytes(0, 0));
            Equal(await Receive(context), stale);
            Require(context.Mailbox.Count == 0);

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static Task Bind(RuntimeNodeFoundationHostActor actor, int lane)
        => actor.InvokeAsync(context => context.Runtime.ChangeSchedulerBinding(context, I(lane)).AsTask());

    private static async Task ExitDuringGather()
    {
        await using var runtime = Create(true);
        await using var reader = new RuntimeNodeFoundationHostActor(runtime);
        await using var blocker = new RuntimeNodeFoundationHostActor(runtime);
        await using var signaler = new RuntimeNodeFoundationHostActor(runtime);
        await Bind(reader, First);
        await Bind(signaler, First);
        await Bind(blocker, Second);
        var deadline = RuntimeNodeFoundationHostActorParameters.Deadline;
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var queued = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var release = new ManualResetEventSlim();
        Task held = blocker.Invoke(_ =>
        {
            entered.TrySetResult();
            Require(release.Wait(deadline));

            return true;
        });
        Task<Term> query;
        try
        {
            await entered.Task.WaitAsync(deadline);
            query = reader.InvokeAsync(async context =>
            {
                ValueTask<Term> pending = Statistics(context);
                Require(!pending.IsCompleted);
                queued.TrySetResult();

                return await pending;
            });
            await Task.WhenAny(query, queued.Task).WaitAsync(deadline);
            if (query.IsCompleted) await query;
            Require(queued.Task.IsCompletedSuccessfully && !query.IsCompleted);
            await signaler.Invoke(context =>
            {
                runtime.Exit(context, reader.Process.Pid, A(ProcessExitSignals.Kill));

                return true;
            });
            Require(!reader.Process.Completion.IsCompleted && !query.IsCompleted);
        }
        finally
        {
            release.Set();
        }
        await held;
        await StatisticsTrapTestAccess.Failed(query);
        Equal(await reader.Process.Completion.WaitAsync(deadline), A(ProcessExitReasons.Killed));
        Require((await reader.Ready).Mailbox.Count == 0);
        runtime.AssertManagedOnly();
    }
}
