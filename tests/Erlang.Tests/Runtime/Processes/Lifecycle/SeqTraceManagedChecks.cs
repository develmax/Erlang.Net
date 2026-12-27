using System.Numerics;
using static Erlang.Term;
using static Erlang.Tests.SeqTraceManagedTestNames;
using Api = Erlang.SeqTraceFunctionNames;
using Trace = Erlang.SequenceTraceNames;

namespace Erlang.Tests;

internal static class SeqTraceManagedChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Selection, Startup);
        test(Tokens, Roundtrip);
        test(Info, TokenOwnership);
        test(Errors, InvalidCalls);
        test(Events, LocalTracer);
        test(DefaultTracer, DefaultTracerLifetime);
    }

    private static Task<ProcessRuntime> Create() =>
        ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection([RuntimeModuleSelection.Managed(Trace.Module)]),
            new RuntimeLibraryStartupOptions { ManagedOnly = true },
            CancellationToken.None
        );

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(Failure);
    }

    private static void Equal(Term actual, Term expected)
    {
        if (!expected.Equals(actual))
            throw new InvalidOperationException($"{Failure} {actual} != {expected}");
    }

    private static ValueTask<Term> Call(ProcessContext context, string function, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            Trace.Module,
            function,
            arguments
        );

    private static async Task Startup()
    {
        await using var defaults = new ProcessRuntime();
        Require(!defaults.Modules.IsModuleLoaded(Trace.Module));
        await using var runtime = await Create();
        var row = runtime.LibrarySelection.Modules.Single(choice => choice.Module == Trace.Module);
        Require(row.Backend == RuntimeModuleBackend.Managed && row.InputSha256 is null && row.NativePrimitives.Count == 0);
        Require(row.ManagedAssemblies.Any(assembly => assembly.ModuleVersionId == typeof(SeqTraceModule).Module.ModuleVersionId));
        Require(row.Exports.Select(item => (item.Name, item.Arity)).ToHashSet().SetEquals(Exports));
        foreach (var (function, arity) in Exports)
            Require(runtime.Modules.HasExport(Trace.Module, function, arity));
        runtime.AssertManagedOnly();
    }

    private static async Task Roundtrip()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Equal(await Call(context, Api.GetToken), Nil.Value);
            for (int flags = 0; flags <= AllFlags; flags++)
            {
                Term label = Tuple(A(Label), I(flags));
                Term raw = Tuple(
                    new Integer((BigInteger.One << WideBit) | flags),
                    label,
                    I(-2),
                    A(Invalid),
                    I(3)
                );
                Equal(await Call(context, Api.SetToken, raw), A(Trace.Success));
                Term expected = Tuple(
                    I(flags),
                    label,
                    I(-2),
                    context.Self,
                    I(3)
                );
                Equal(await Call(context, Api.GetToken), expected);
                Equal(await Call(context, Api.GetToken, A(Trace.Serial)), Tuple(A(Trace.Serial), Tuple(I(3), I(-2))));
                Equal(await Call(context, Api.SetToken, Nil.Value), expected);
            }
            Equal(await Call(context, Api.SetToken, Tuple(
                I(-1),
                I(8),
                I(4),
                Nil.Value,
                I(0)
            )), A(Trace.Success));
            Equal(await Call(context, Api.GetToken), Tuple(
                I(AllFlags),
                I(8),
                I(4),
                context.Self,
                I(0)
            ));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task TokenOwnership()
    {
        await using var runtime = await Create();
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        await using var observer = new RuntimeNodeFoundationHostActor(runtime);
        Term label = Tuple(A(Label), Term.String(Label), new Integer(BigInteger.One << WideBit));
        Term token = Tuple(
            I(1),
            label,
            I(9),
            owner.Process.Pid,
            I(6)
        );
        Term key = A(Trace.Token);
        Term local = await owner.InvokeAsync(async context =>
        {
            await Call(context, Api.SetToken, token);

            return await Call(context, Api.GetToken);
        });
        Equal(local, token);
        await owner.InvokeAsync(context =>
            Call(
                context,
                Api.SetToken,
                A(Trace.Serial),
                Tuple(I(11), I(12))
            ).AsTask());
        Term row = Tuple(key, Tuple(
            I(1),
            label,
            I(12),
            owner.Process.Pid,
            I(11)
        ));
        // A foreign process_info request is an ordered control signal. Keep the owner in receive.
        Term wake = A(Trace.Success);
        var receiving = owner.InvokeAsync(context => context.ReceiveAsync<Term>(
            value => value, RuntimeNodeFoundationHostActorParameters.Deadline).AsTask());
        Term remote;
        try
        {
            remote = await observer.InvokeAsync(context =>
                runtime.Modules.Call(
                    context,
                    ErlangModuleNames.Module,
                    ProcessInfoNames.Function,
                    owner.Process.Pid,
                    List(key, key)
                ).AsTask());
            Equal(remote, List(row, row));
            Equal(await observer.InvokeAsync(context => Call(context, Api.ResetTrace).AsTask()), CoreModules.Boolean(true));
        }
        finally
        {
            runtime.Send(owner.Process.Pid, wake);
            Equal((await receiving)!, wake);
        }
        Require(await owner.Invoke(context => context.TermHeap506.Collect()) > 0);
        Equal(await owner.InvokeAsync(context => Call(context, Api.GetToken).AsTask()), Nil.Value);
        Equal(local, token);
        Equal(remote, List(row, row));
        runtime.AssertManagedOnly();
    }

    private static async Task InvalidCalls()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            async Task Frames(
                string reason,
                string function,
                Term[] arguments,
                params Term[] expected
            )
            {
                try
                {
                    await Call(context, function, arguments);
                }
                catch (ErlangException error)
                {
                    Require(error.ExceptionClass == ErlangExceptionClasses.Error);
                    Equal(error.Reason, A(reason));
                    var frames = Cons.Items(error.StackTraceTerm)
                        .Where(item => item is TupleTerm { Items: [Atom { Name: Trace.Module }, _, _, _] });
                    Equal(Cons.From(frames), List(expected));

                    return;
                }

                throw new InvalidOperationException(Failure);
            }

            static Term Frame(string function, Term arguments, int line) =>
                Tuple(
                    A(Trace.Module),
                    A(function),
                    arguments,
                    List(Tuple(A(ErlangSourceLocationNames.File), Term.String(SourceFile)), Tuple(A(ErlangSourceLocationNames.Line), I(line)))
                );
            Term bad = A(Invalid);
            await Frames(
                ErlangErrorReasons.FunctionClause,
                Api.SetToken,
                [bad],
                Frame(Api.SetToken, List(bad), 426)
            );
            await Frames(
                ErlangErrorReasons.BadArithmetic,
                Api.SetToken,
                [Tuple(
                    bad,
                    I(3),
                    I(1),
                    bad,
                    I(0)
                )],
                Frame(Decode, I(1), 607),
                Frame(Api.SetToken, I(1), 429)
            );
            Equal(await Call(context, Api.GetToken), Nil.Value);
            await Frames(
                ErlangErrorReasons.BadArgument,
                Api.SetToken,
                [Tuple(
                    I(1),
                    I(3),
                    bad,
                    bad,
                    I(0)
                )],
                Frame(Write, I(1), 601)
            );
            Equal(await Call(context, Api.GetToken), Tuple(
                I(0),
                I(3),
                I(0),
                context.Self,
                I(0)
            ));
            await Frames(
                ErlangErrorReasons.BadArgument,
                Api.Print,
                [bad, I(1)],
                Frame(Api.Print, List(bad, I(1)), 540)
            );
            await Frames(
                ErlangErrorReasons.BadArgument,
                Api.SetSystemTracer,
                [Tuple(I(1), bad)],
                Frame(Api.SetSystemTracer, I(1), 574)
            );
            await Frames(
                ErlangErrorReasons.UndefinedFunction,
                Api.SetSystemTracer,
                [Tuple(A(MissingModule), bad)],
                Frame(Api.SetSystemTracer, I(1), 576)
            );

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task DefaultTracerLifetime()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        Term disabled = CoreModules.Boolean(false);
        Term module = A(Trace.DefaultTracer);

        async Task<Term> Set(Term value) => await actor.InvokeAsync(context => runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            Trace.SystemFlag,
            A(Trace.SystemTracer),
            value
        ).AsTask());

        async Task<Term> Read() => await actor.InvokeAsync(context => Call(context, Api.GetSystemTracer).AsTask());

        Pid previous;
        await using (var first = new RuntimeNodeFoundationHostActor(runtime))
        {
            previous = first.Process.Pid;
            Equal(await Set(Tuple(module, previous)), disabled);
            Equal(await Read(), previous);
            Equal(await Set(previous), previous);
        }
        Equal(await Set(disabled), previous);
        await using (var second = new RuntimeNodeFoundationHostActor(runtime))
        {
            Equal(await Set(Tuple(module, second.Process.Pid)), disabled);
            foreach (Term invalid in new[] { Tuple(module, previous), Tuple(module, disabled), Tuple(A(MissingModule), second.Process.Pid) })
            {
                try
                {
                    await Set(invalid);
                    throw new InvalidOperationException(Failure);
                }
                catch (ErlangException error)
                {
                    Equal(error.Reason, A(ErlangErrorReasons.BadArgument));
                }
                Equal(await Read(), second.Process.Pid);
            }
        }
        Equal(await Read(), disabled);
        Equal(await Set(disabled), disabled);
        runtime.AssertManagedOnly();
    }

    private static async Task LocalTracer()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await using var tracer = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Equal(await Call(context, Api.SetSystemTracer, tracer.Process.Pid), CoreModules.Boolean(false));
            Equal(await Call(
                context,
                Api.SetToken,
                A(Trace.Label),
                I(8)
            ), I(0));
            Equal(await Call(
                context,
                Api.SetToken,
                A(Trace.PrintEvent),
                CoreModules.Boolean(true)
            ), CoreModules.Boolean(false));
            Equal(await Call(
                context,
                Api.Print,
                I(7),
                I(0)
            ), A(Trace.Success));
            Equal(await Call(
                context,
                Api.Print,
                I(8),
                I(1)
            ), A(Trace.Success));
            Equal(await Call(context, Api.Print, I(2)), A(Trace.Success));
            Equal(await Call(context, Api.ResetTrace), CoreModules.Boolean(true));
            Equal(await Call(context, Api.GetSystemTracer), tracer.Process.Pid);
            Equal(await Call(context, Api.SetSystemTracer, CoreModules.Boolean(false)), tracer.Process.Pid);

            return true;
        });
        await tracer.InvokeAsync(async context =>
        {
            for (int serial = 1; serial <= 2; serial++)
            {
                Term eventInfo = Tuple(
                    A(Trace.PrintEvent),
                    Tuple(I(0), I(serial)),
                    actor.Process.Pid,
                    Nil.Value,
                    I(serial)
                );
                Term message = (await context.ReceiveAsync<Term>(value => value, RuntimeNodeFoundationHostActorParameters.Deadline))!;
                Equal(message, Tuple(A(Trace.Message), I(8), eventInfo));
            }
            Require(context.Mailbox.Count == 0);

            return true;
        });
        runtime.AssertManagedOnly();
    }
}
