using System.Numerics;
using static Erlang.Term;
using static Erlang.Tests.TimeOffsetFlagTestNames;
using Clock = Erlang.ErlangClockNames;
using Mode = Erlang.RuntimeTimeWarpMode;
using MonitorOption = Erlang.ProcessMonitorOptionNames;

namespace Erlang.Tests;

internal static class TimeOffsetFlagChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Modes, Profiles);
        test(Concurrent, CompetingFinalizers);
        test(Aliases, PriorityAlias);
        test(AliasLifetime, AliasAfterChange);
        test(Drift, ClockChanges);
        test(Shutdown, Retirement);
    }

    private static ProcessRuntime Create(Mode mode) => new(new ProcessRuntimeOptions
    {
        ManagedOnly = true,
        TimeWarpMode = mode
    });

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

    private static ValueTask<Term> Bif(ProcessContext context, string function, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            function,
            args
        );

    private static ValueTask<Term> Status(ProcessContext context)
        => Bif(context, SequenceTraceNames.SystemInfo, A(Clock.TimeOffset));

    private static ValueTask<Term> FinalizeOffset(ProcessContext context)
        => Bif(
            context,
            SequenceTraceNames.SystemFlag,
            A(Clock.TimeOffset),
            A(RuntimeSystemFlagNames.FinalizeTimeOffset)
        );

    private static ValueTask<Term> Watch(ProcessContext context, params Term[] options)
        => Bif(
            context,
            ErlangModuleNames.Monitor,
            A(ProcessMonitorKinds.TimeOffset),
            A(ClockMonitorNames.Service),
            List(options)
        );

    private static ValueTask<Term> Stop(ProcessContext context, Term reference)
        => Bif(
            context,
            ErlangModuleNames.Demonitor,
            reference,
            List(A(MonitorOption.Flush), A(MonitorOption.Info))
        );

    private static async Task<Term> Change(ProcessContext context, Term tag, Term reference)
    {
        Term message = await context.ReceiveAsync<Term>(value => value, RuntimeNodeFoundationHostActorParameters.Deadline)
            ?? throw new TimeoutException(Failed);
        Term offset = await Bif(context, Clock.TimeOffset);
        Equal(message, Tuple(
            tag,
            reference,
            A(ProcessMonitorKinds.TimeOffset),
            A(ClockMonitorNames.Service),
            offset
        ));

        return offset;
    }

    private static async Task Profiles()
    {
        foreach (var (mode, name, first, next) in new[]
        {
            (Mode.MultiTimeWarp, Clock.MultiTimeWarp, Clock.VolatileOffset, Clock.VolatileOffset),
            (Mode.SingleTimeWarp, Clock.SingleTimeWarp, Clock.Preliminary, Clock.Final),
            (Mode.NoTimeWarp, Clock.NoTimeWarp, Clock.Final, Clock.Final)
        })
        {
            await using var runtime = await ProcessRuntime.CreateWithOptionsAsync(
                new RuntimeLibrarySelection([RuntimeModuleSelection.Managed(ErlangModuleNames.Module)]),
                new RuntimeLibraryStartupOptions { ManagedOnly = true, TimeWarpMode = mode },
                CancellationToken.None
            );
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);
            await actor.InvokeAsync(async context =>
            {
                Equal(await Bif(context, SequenceTraceNames.SystemInfo, A(Clock.TimeWarpMode)), A(name));
                Equal(await Status(context), A(first));
                try
                {
                    await Bif(
                        context,
                        SequenceTraceNames.SystemFlag,
                        A(Clock.TimeOffset),
                        A(Invalid)
                    );
                    throw new InvalidOperationException(Failed);
                }
                catch (ErlangException error)
                {
                    Equal(error.Reason, A(ErlangErrorReasons.BadArgument));
                }
                Equal(await Status(context), A(first));
                Equal(await FinalizeOffset(context), A(first));
                Equal(await Status(context), A(next));
                Term offset = await Bif(context, Clock.TimeOffset);
                Equal(await FinalizeOffset(context), A(next));
                Equal(await Bif(context, Clock.TimeOffset, A(Clock.Native)), offset);

                return true;
            });
            runtime.AssertManagedOnly();
        }
        try
        {
            await using var invalid = Create((Mode)int.MaxValue);
        }
        catch (ArgumentOutOfRangeException)
        {
            return;
        }

        throw new InvalidOperationException(Failed);
    }

    private static async Task CompetingFinalizers()
    {
        await using var runtime = Create(Mode.SingleTimeWarp);
        await using var independent = Create(Mode.SingleTimeWarp);
        await using var first = new RuntimeNodeFoundationHostActor(runtime);
        await using var second = new RuntimeNodeFoundationHostActor(runtime);
        await using var observer = new RuntimeNodeFoundationHostActor(runtime);
        Term reference = await observer.InvokeAsync(context => Watch(context).AsTask());
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int ready = 0;

        async Task<Term> Request(ProcessContext context)
        {
            if (Interlocked.Increment(ref ready) == 2)
                start.TrySetResult();
            await start.Task.WaitAsync(RuntimeNodeFoundationHostActorParameters.Deadline);

            return await FinalizeOffset(context);
        }
        Term[] states = await Task.WhenAll(first.InvokeAsync(Request), second.InvokeAsync(Request));
        Require(states.Contains(A(Clock.Preliminary)) && states.Contains(A(Clock.Final)));
        await observer.InvokeAsync(async context =>
        {
            await Change(context, A(ClockMonitorNames.Change), reference);
            Equal(await FinalizeOffset(context), A(Clock.Final));
            Require(context.Mailbox.Count == 0);
            Equal(await Stop(context, reference), CoreModules.Boolean(true));

            return true;
        });
        Require(independent.Clock.Status == Clock.Preliminary);
        runtime.AssertManagedOnly();
        independent.AssertManagedOnly();
    }

    private static async Task PriorityAlias()
    {
        await using var runtime = Create(Mode.SingleTimeWarp);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term tag = Tuple(A(Tag), Term.String(Tag), runtime.MakeReference());
            Term reference = await Watch(
                context,
                Tuple(A(MonitorOption.Tag), tag),
                A(MonitorOption.Priority),
                Tuple(A(MonitorOption.Alias), A(MonitorOption.ReplyDemonitor))
            );
            Term ordinary = await Watch(context);
            runtime.Send(context.Self, A(Marker));
            context.TermHeap506.Collect();
            Equal(await FinalizeOffset(context), A(Clock.Preliminary));
            context.TermHeap506.Collect();
            await Change(context, tag, reference);
            Equal(await Stop(context, ordinary), CoreModules.Boolean(true));
            Equal(await Stop(context, reference), CoreModules.Boolean(true));
            Equal(await Bif(context, ProcessAliasNames.Unalias, reference), CoreModules.Boolean(false));
            Equal((await context.ReceiveAsync<Term>(value => value, TimeSpan.Zero))!, A(Marker));
            Require(context.Mailbox.Count == 0);

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task AliasAfterChange()
    {
        foreach (string mode in new[] { ProcessAliasNames.Explicit, MonitorOption.Demonitor, MonitorOption.ReplyDemonitor })
        {
            await using var runtime = Create(Mode.SingleTimeWarp);
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);
            await using var sender = new RuntimeNodeFoundationHostActor(runtime);
            Term alias = await actor.InvokeAsync(async context =>
            {
                Term reference = await Watch(context, Tuple(A(MonitorOption.Alias), A(mode)));
                Equal(await FinalizeOffset(context), A(Clock.Preliminary));
                await Change(context, A(ClockMonitorNames.Change), reference);

                return reference;
            });
            Term first = runtime.MakeReference();
            Term direct = runtime.MakeReference();
            await sender.InvokeAsync(async context =>
            {
                Equal(await Bif(
                    context,
                    ErlangBasicBifNames.Send,
                    alias,
                    first
                ), first);
                Equal(await Bif(
                    context,
                    ErlangBasicBifNames.Send,
                    actor.Process.Pid,
                    direct
                ), direct);

                return true;
            });
            await actor.InvokeAsync(async context =>
            {
                async Task<Term> Next() => await context.ReceiveAsync<Term>(value => value, RuntimeNodeFoundationHostActorParameters.Deadline)
                    ?? throw new TimeoutException(Failed);
                Equal(await Next(), first);
                Equal(await Next(), direct);
                if (mode != MonitorOption.ReplyDemonitor)
                {
                    Equal(await Bif(
                        context,
                        ErlangBasicBifNames.Send,
                        alias,
                        A(Marker)
                    ), A(Marker));
                    Equal(await Next(), A(Marker));
                    if (mode == ProcessAliasNames.Explicit)
                        Equal(await Bif(context, ProcessAliasNames.Unalias, alias), CoreModules.Boolean(true));
                    else
                        Equal(await Stop(context, alias), CoreModules.Boolean(true));
                }
                Equal(await Bif(
                    context,
                    ErlangBasicBifNames.Send,
                    alias,
                    first
                ), first);
                Require(await context.ReceiveAsync<Term>(value => value, TimeSpan.Zero) is null);
                Equal(await Stop(context, alias), CoreModules.Boolean(mode == ProcessAliasNames.Explicit));

                return true;
            });
            runtime.AssertManagedOnly();
        }
    }

    private static async Task ClockChanges()
    {
        await using var runtime = Create(Mode.MultiTimeWarp);
        await using var fixedTime = Create(Mode.NoTimeWarp);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term reference = await Watch(context);
            BigInteger original = runtime.Clock.OffsetNanoseconds;
            BigInteger unchanged = fixedTime.Clock.OffsetNanoseconds;
            BigInteger leap = original + LeapSeconds * ErlangClockParameters.NanosecondsPerSecond;
            runtime.CorrectTimeOffset(original + 1);
            Require(runtime.Clock.OffsetNanoseconds == original);
            fixedTime.CorrectTimeOffset(leap);
            Require(fixedTime.Clock.OffsetNanoseconds == unchanged);
            runtime.CorrectTimeOffset(leap);
            Term next = await Change(context, A(ClockMonitorNames.Change), reference);
            Equal(
                next,
                new Integer(ErlangClockState.Floor(leap * ErlangClockUnits.NativeFrequency, ErlangClockParameters.NanosecondsPerSecond))
            );
            Term now = await Bif(context, Clock.Now);
            runtime.CorrectTimeOffset(leap);
            Require(context.Mailbox.Count == 0);
            Equal(await FinalizeOffset(context), A(Clock.VolatileOffset));
            runtime.CorrectTimeOffset(original);
            await Change(context, A(ClockMonitorNames.Change), reference);
            Require((await Bif(context, Clock.Now)).CompareTo(now) > 0);
            Equal(await Stop(context, reference), CoreModules.Boolean(true));

            return true;
        });
        runtime.AssertManagedOnly();
        fixedTime.AssertManagedOnly();
    }

    private static async Task Retirement()
    {
        var runtime = Create(Mode.MultiTimeWarp);
        var actor = new RuntimeNodeFoundationHostActor(runtime);
        BigInteger initial = runtime.Clock.OffsetNanoseconds;
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task corrections = Task.Run(async () =>
        {
            await start.Task;
            for (int i = 1; i <= Repetitions; i++)
                runtime.CorrectTimeOffset(initial + i * ErlangClockParameters.NanosecondsPerSecond);
        });
        try
        {
            await actor.InvokeAsync(context => Watch(context, Tuple(A(MonitorOption.Tag), Term.String(Tag))).AsTask());
        }
        finally
        {
            start.TrySetResult();
            try
            {
                await actor.DisposeAsync();
            }
            finally
            {
                await Task.WhenAll(corrections, runtime.DisposeAsync().AsTask()).WaitAsync(RuntimeNodeFoundationHostActorParameters.Deadline);
            }
        }
        BigInteger stopped = runtime.Clock.OffsetNanoseconds;
        runtime.CorrectTimeOffset(stopped + ErlangClockParameters.NanosecondsPerSecond);
        Require(runtime.Clock.OffsetNanoseconds == stopped);
        runtime.AssertManagedOnly();
    }
}
