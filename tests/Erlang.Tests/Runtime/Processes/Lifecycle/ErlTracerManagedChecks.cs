using static Erlang.Term;
using static Erlang.Tests.ErlTracerManagedTestNames;
using Api = Erlang.ErlTracerNames;
using Seq = Erlang.SeqTraceFunctionNames;
using Trace = Erlang.SequenceTraceNames;
using Mode = Erlang.ProcessMessageQueueDataNames;

namespace Erlang.Tests;

internal static class ErlTracerManagedChecks
{
    internal static void Register(Action<string, Func<Task>> test)
    {
        test(Selection, Preload);
        test(Errors, InvalidCalls);
        test(Routing, Enablement);
        test(Queue, Delivery);
        test(Stamps, Timestamps);
        test(Ports, RamPort);
        test(Sequential, SequentialTracer);
    }

    private static Task<ProcessRuntime> Create(bool files = false) =>
        ProcessRuntime.CreateWithOptionsAsync(
            new RuntimeLibrarySelection([
                RuntimeModuleSelection.Managed(ErlTracerModule.Name),
                RuntimeModuleSelection.Managed(Trace.Module)
            ]),
            new RuntimeLibraryStartupOptions(bootstrapFileSystem: files) { ManagedOnly = true },
            CancellationToken.None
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

    private static ValueTask<Term> Call(ProcessContext context, string function, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            ErlTracerModule.Name,
            function,
            arguments
        );

    private static ValueTask<Term> Bif(ProcessContext context, string function, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            function,
            arguments
        );

    private static async Task<Term> Receive(ProcessContext context) =>
        await context.ReceiveAsync<Term>(v => v, RuntimeNodeFoundationHostActorParameters.Deadline)
            ?? throw new TimeoutException(Failure);

    private static async Task Preload()
    {
        await using var defaults = new ProcessRuntime();
        Require(!defaults.Modules.IsModuleLoaded(ErlTracerModule.Name));
        await using var runtime = await Create();
        var selected = runtime.LibrarySelection.Modules.Single(m => m.Module == ErlTracerModule.Name);
        Require(selected.Backend == RuntimeModuleBackend.Managed && selected.InputSha256 is null);
        Require(selected.NativePrimitives.Count == 0);
        Require(selected.ManagedAssemblies.Single().ModuleVersionId == typeof(ErlTracerModule).Module.ModuleVersionId);
        Require(selected.Exports.Select(entry => (entry.Name, entry.Arity)).ToHashSet().SetEquals(Exports));
        Require(runtime.Modules.PreloadedModules.Contains(ErlTracerModule.Name));
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term exports = Cons.From(Exports.Select(item => Tuple(A(item.Name), I(item.Arity))));
            Equal(await Call(context, Api.ModuleInfo, A(ModuleInformationKeys.Exports)), exports);
            Equal(await Call(context, Api.ModuleInfo, A(ModuleInformationKeys.Md5)), selected.NativeMd5);
            Equal(await Call(context, Api.ModuleInfo, A(ModuleInformationKeys.Nifs)), Nil.Value);
            foreach (var row in Cons.Items(await Call(context, Api.ModuleInfo)).Cast<TupleTerm>())
                Equal(await Call(context, Api.ModuleInfo, row.Items[0]), row.Items[1]);
            var callbacks = Cons.Items(await Call(context, Api.Behaviour, A(Api.Callbacks))).ToArray();
            var optional = Cons.Items(await Call(context, Api.Behaviour, A(Api.Optional))).ToArray();
            Require(callbacks.Length == CallbackCount && optional.Length == OptionalCount);
            Require(callbacks.Distinct().Count() == CallbackCount);
            Require(optional.All(callbacks.Contains));
            Require(!optional.Contains(Tuple(A(Api.Enabled), I(3))) && !optional.Contains(Tuple(A(Api.Trace), I(5))));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task InvalidCalls()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            async Task AssertFrame(
                string entry,
                Term[] args,
                Term expectedReason,
                Term expectedFrame
            )
            {
                try
                {
                    await Call(context, entry, args);
                }
                catch (ErlangException error)
                {
                    Require(error.ExceptionClass == ErlangExceptionClasses.Error);
                    Equal(error.Reason, expectedReason);
                    Equal(((Cons)error.StackTraceTerm).Head, expectedFrame);

                    return;
                }

                throw new InvalidOperationException(Failure);
            }

            Term module = A(ErlTracerModule.Name);
            Term bad = A(Unknown);
            await AssertFrame(
                Api.Behaviour,
                [bad],
                A(ErlangErrorReasons.FunctionClause),
                Tuple(
                    module,
                    A(Api.BehaviourClause),
                    List(bad),
                    Nil.Value
                )
            );
            Term failure = Tuple(A(NifNativeDefaultLoaderNames.Reload), Term.String(NifNativeLoadReasonText.Reload544));
            await AssertFrame(
                Api.OnLoad,
                [],
                Tuple(A(ErlangErrorReasons.CaseClause), Tuple(A(ErlangExceptionClasses.Error), failure)),
                Tuple(
                    module,
                    A(Api.OnLoad),
                    I(0),
                    List(
                        Tuple(A(ErlangSourceLocationNames.File), Term.String(Api.SourceFile)),
                        Tuple(A(ErlangSourceLocationNames.Line), I(Api.LoadLine))
                    )
                )
            );
            await AssertFrame(
                Api.ModuleInfo,
                [bad],
                A(ErlangErrorReasons.BadArgument),
                Tuple(
                    A(ErlangModuleNames.Module),
                    A(ErlangModuleNames.GetModuleInformation),
                    List(module, bad),
                    List(Tuple(A(ErlangErrorMetadataNames.ErrorInfo), ErlangErrorHelperMetadata.Info))
                )
            );
            Equal(await Call(
                context,
                Api.Enabled,
                A(Api.TraceStatus),
                context.Self,
                A(Tracee)
            ), A(Api.Record));

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task Enablement()
    {
        await using var runtime = await Create();
        await using var other = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await using var foreign = new RuntimeNodeFoundationHostActor(other);
        var dead = runtime.Spawn(_ => ValueTask.FromResult<Term>(Nil.Value));
        Equal(await dead.Completion.WaitAsync(RuntimeNodeFoundationHostActorParameters.Deadline), A(ProcessExitReasons.Normal));
        await actor.InvokeAsync(async context =>
        {
            Term status = A(Api.TraceStatus);
            Term send = A(Trace.Send);
            Term tracee = A(Tracee);
            Term discard = A(Api.Discard);
            Equal(await Call(
                context,
                Api.Enabled,
                status,
                context.Self,
                context.Self
            ), discard);
            Equal(await Call(
                context,
                Api.Enabled,
                send,
                context.Self,
                tracee
            ), A(Api.Record));
            foreach (Term unavailable in new Term[]
            {
                dead.Pid, foreign.Process.Pid, new Pid(RemoteNode, 1), new PortTerm(RemoteNode, 1),
                Nil.Value, A(Unknown), Tuple(A(ErlTracerModule.Name), context.Self)
            })
            {
                Equal(await Call(
                    context,
                    Api.Enabled,
                    status,
                    unavailable,
                    tracee
                ), A(Api.Remove));
                Equal(await Call(
                    context,
                    Api.Enabled,
                    send,
                    unavailable,
                    tracee
                ), discard);
                Equal(await Call(
                    context,
                    Api.Trace,
                    send,
                    unavailable,
                    tracee,
                    A(Event),
                    Nil.Value
                ), A(Api.Success));
            }
            Require(context.Mailbox.Count == 0);

            return true;
        });
        Require(await foreign.Invoke(context => context.Mailbox.Count) == 0);
        runtime.AssertManagedOnly();
        other.AssertManagedOnly();
    }

    private static async Task Delivery()
    {
        await using var runtime = await Create();
        await using var source = new RuntimeNodeFoundationHostActor(runtime);
        await using var tracer = new RuntimeNodeFoundationHostActor(runtime);
        Term binary = new BitString(Enumerable.Range(0, PayloadLength).Select(i => unchecked((byte)i)).ToArray());
        Term body = Tuple(A(Protocol), binary);
        Term extra = A(ErlangBooleanAtoms.False);
        Term result = A(ErlangBooleanAtoms.True);
        Term lane = I(2);
        Term options = new MapTerm([new(A(Api.Extra), extra), new(A(Api.MatchResult), result), new(A(Api.Scheduler), lane)]);
        Term full = Tuple(
            A(ProcessTraceNames.Message),
            I(Label),
            A(Trace.Message),
            body,
            extra,
            result,
            lane
        );
        Term simple = Tuple(A(Trace.Message), I(Label), body);
        foreach (string mode in new[] { Mode.OnHeap, Mode.OffHeap })
        {
            await tracer.InvokeAsync(context => Bif(
                context,
                ErlangModuleNames.ProcessFlag,
                A(Mode.Flag),
                A(mode)
            ).AsTask());
            await source.InvokeAsync(async context =>
            {
                Term recipient = tracer.Process.Pid;
                Equal(await Call(
                    context,
                    Api.Trace,
                    A(Trace.Message),
                    recipient,
                    I(Label),
                    body,
                    options
                ), A(Api.Success));
                Equal(await Call(
                    context,
                    Api.Trace,
                    A(Trace.Message),
                    recipient,
                    I(Label),
                    body,
                    Nil.Value
                ), A(Api.Success));
                context.TermHeap506.Collect();

                return true;
            });
            await tracer.InvokeAsync(async context =>
            {
                context.TermHeap506.Collect();
                Equal(await Receive(context), full);
                Equal(await Receive(context), simple);
                Require(context.Mailbox.Count == 0);

                return true;
            });
        }
        runtime.AssertManagedOnly();
    }

    private static async Task Timestamps()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            ValueTask<Term> Invoke(string mode) => Call(
                context,
                Api.Trace,
                A(Trace.Send),
                context.Self,
                context.Self,
                A(Event),
                new MapTerm([new(A(Api.Timestamp), A(mode))])
            );

            Equal(await Invoke(Unknown), A(Api.Success));
            Require(context.Mailbox.Count == 0);
            foreach (string kind in new[] { Api.Timestamp, Api.Monotonic, Api.StrictMonotonic, Api.CpuTimestamp })
            {
                if (kind == Api.CpuTimestamp && !OperatingSystem.IsLinux())
                {
                    try
                    {
                        await Invoke(kind);
                        throw new InvalidOperationException(Failure);
                    }
                    catch (ErlangException error)
                    {
                        Equal(error.Reason, A(ErlangErrorReasons.BadArgument));
                    }
                    continue;
                }
                for (int index = 0; index < 2; index++)
                {
                    Equal(await Invoke(kind), A(Api.Success));
                    var tuple = (TupleTerm)await Receive(context);
                    Require(tuple.Items.Count == 5);
                    Equal(tuple.Items[0], A(ProcessTraceNames.TimestampedMessage));
                    Require(kind switch
                    {
                        Api.Monotonic => tuple.Items[4] is Integer,
                        Api.StrictMonotonic => tuple.Items[4] is TupleTerm { Items: [Integer, Integer] },
                        _ => tuple.Items[4] is TupleTerm { Items: [Integer, Integer, Integer] }
                    });
                }
            }
            Require(context.Mailbox.Count == 0);

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task RamPort()
    {
        await using var runtime = await Create(files: true);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term port = await Bif(
                context,
                PortNames.Open,
                Tuple(A(PortNames.Spawn), A(RamFileDriverProtocol.Name)),
                List(A(PortNames.Binary))
            );
            Term status = A(Api.TraceStatus);
            Term send = A(Trace.Send);
            Term source = A(Tracee);
            Term message = A(Event);
            Term output = A(PortNames.Output);
            Term envelope = Tuple(
                A(ProcessTraceNames.Message),
                source,
                send,
                message
            );
            int length = ExternalTermFormat.Encode(envelope).Length;
            Equal(await Call(
                context,
                Api.Enabled,
                status,
                port,
                context.Self
            ), A(Api.Record));
            Equal(await Call(
                context,
                Api.Enabled,
                send,
                port,
                port
            ), A(Api.Discard));
            Equal(await Bif(
                context,
                PortNames.Info,
                port,
                output
            ), Tuple(output, I(0)));
            for (int index = 1; index <= 3; index++)
            {
                Equal(await Call(
                    context,
                    Api.Trace,
                    send,
                    port,
                    source,
                    message,
                    Nil.Value
                ), A(Api.Success));
                Equal(await Bif(
                    context,
                    PortNames.Info,
                    port,
                    output
                ), Tuple(output, I(index * length)));
            }
            Equal(await Bif(context, PortNames.Close, port), A(ErlangBooleanAtoms.True));
            Equal(await Call(
                context,
                Api.Enabled,
                status,
                port,
                context.Self
            ), A(Api.Remove));
            Equal(await Call(
                context,
                Api.Trace,
                send,
                port,
                source,
                message,
                Nil.Value
            ), A(Api.Success));
            Require(context.Mailbox.Count == 0);

            return true;
        });
        runtime.AssertManagedOnly();
    }

    private static async Task SequentialTracer()
    {
        await using var runtime = await Create();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await using var tracer = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            ValueTask<Term> TraceCall(string function, params Term[] args)
                => runtime.Modules.Call(
                    context,
                    Trace.Module,
                    function,
                    args
                );

            Term target = tracer.Process.Pid;
            Term descriptor = Tuple(A(ErlTracerModule.Name), target);
            Equal(await TraceCall(Seq.SetSystemTracer, descriptor), A(ErlangBooleanAtoms.False));
            Equal(await TraceCall(Seq.GetSystemTracer), target);
            Equal(await TraceCall(Seq.SetToken, A(Trace.Label), I(Label)), I(0));
            Equal(await TraceCall(Seq.SetToken, A(Trace.PrintEvent), A(ErlangBooleanAtoms.True)), A(ErlangBooleanAtoms.False));
            Equal(await TraceCall(Seq.Print, A(Event)), A(Trace.Success));
            Equal(await TraceCall(Seq.ResetTrace), A(ErlangBooleanAtoms.True));
            Equal(await TraceCall(Seq.SetSystemTracer, A(ErlangBooleanAtoms.False)), target);

            return true;
        });
        Term details = Tuple(
            A(Trace.PrintEvent),
            Tuple(I(0), I(1)),
            actor.Process.Pid,
            Nil.Value,
            A(Event)
        );
        Equal(await tracer.InvokeAsync(Receive), Tuple(A(Trace.Message), I(Label), details));
        runtime.AssertManagedOnly();
    }
}
