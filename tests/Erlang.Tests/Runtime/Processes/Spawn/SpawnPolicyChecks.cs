using System.Reflection;
using static Erlang.Term;
using static Erlang.Tests.MinimumHeapFlagNames;
using static Erlang.Tests.SpawnPolicyNames;

namespace Erlang.Tests;

internal static class SpawnPolicyChecks
{
    internal static async Task Physical()
    {
        foreach (bool owned in new[] { false, true })
        {
            await using var runtime = OwnedGuestRuntimeFactory.Create(owned);
            runtime.Modules.Register(
                WorkerModule,
                Worker,
                0,
                RunChild
            );
            await using var actor = new RuntimeNodeFoundationHostActor(runtime);
            await actor.InvokeAsync(async context =>
            {
                var fun = await Call(
                    context,
                    MakeFun,
                    A(WorkerModule),
                    A(Worker),
                    I(0)
                );
                // Changing the parent does not change the VM's child defaults.
                await Call(
                    context,
                    ProcessFlag,
                    A(MinBinary),
                    I(200000)
                );
                foreach (string operation in new[] { ProcessSpawnOptionNames.Function, ProcessSpawnRequestNames.Function })
                {
                    for (int arity = 2; arity <= 5; arity++)
                    {
                        foreach (var (option, words) in new (Term?, int)[]
                        {
                            (null, 46422),
                            (Tuple(A(Queue), A(OffHeap)), 46422),
                            (Tuple(A(MinBinary), I(200000)), 46422),
                            (Tuple(A(ProcessSpawnOptionNames.Priority), A(Normal)), 75113),
                            (Tuple(A(Scheduler), I(0)), 75113),
                            (Tuple(A(MinHeap), I(0)), 75113),
                            (Tuple(A(MaxHeap), I(0)), 75113),
                            (Tuple(A(Sweep), I(ushort.MaxValue)), 75113)
                        })
                        {
                            Term minimum = Tuple(A(MinBinary), I(46423));
                            Term monitor = A(ProcessSpawnOptionNames.Monitor);
                            Term options = option is null ? List(monitor, minimum) : List(monitor, minimum, option);
                            Term launch = await Launch(
                                context,
                                operation,
                                arity,
                                fun,
                                options
                            );
                            var (pid, reference) = await Child(context, launch);
                            await Inspect(context, pid, words);
                            await Finish(context, pid, reference);
                        }
                    }
                }

                return true;
            });
        }
    }

    private static async ValueTask<Term> RunChild(ProcessContext context, IReadOnlyList<Term> arguments)
    {
        var parent = (TupleTerm)await Call(
            context,
            ProcessInfo,
            context.Self,
            A(Parent)
        );
        context.Runtime.Send((Pid)parent.Items[1], context.Self);
        Require((await Receive(context)).Equals(A(Stop)));

        return A(Normal);
    }

    private static ValueTask<Term> Launch(
        ProcessContext context,
        string operation,
        int arity,
        Term fun,
        Term options
    )
    {
        var node = A(context.Runtime.Node);
        Term[] args = arity switch
        {
            2 => [fun, options],
            3 => [node, fun, options],
            4 => [A(WorkerModule), A(Worker), Nil.Value, options],
            5 => [node, A(WorkerModule), A(Worker), Nil.Value, options],
            _ => throw new InvalidOperationException(SpawnPolicyNames.Failure)
        };

        return Call(context, operation, args);
    }

    private static async Task<(Pid, ReferenceTerm)> Child(ProcessContext context, Term launch)
    {
        if (launch is ReferenceTerm id)
        {
            var reply = (TupleTerm)await Receive(context);
            Require(reply.Equals(Tuple(
                A(ProcessSpawnRequestNames.DefaultTag),
                id,
                A(ProcessSpawnRequestNames.Success),
                reply.Items[3]
            )));
            launch = Tuple(reply.Items[3], id);
        }
        var result = (TupleTerm)launch;
        var pid = (Pid)result.Items[0];
        Require(pid.Equals(await Receive(context)));

        return (pid, (ReferenceTerm)result.Items[1]);
    }

    private static async Task Inspect(ProcessContext context, Pid pid, int words)
    {
        Term fields = await Call(
            context,
            ProcessInfo,
            pid,
            List(A(MinBinary), A(Details))
        );
        Require(Value(fields, MinBinary).Equals(I(words)));
        Term details = Value(fields, Details);
        Require(Value(details, YoungBinary).Equals(I(words)));
        Require(Value(details, OldBinary).Equals(I(words)));
    }

    private static async Task Finish(ProcessContext context, Pid pid, ReferenceTerm reference)
    {
        context.Runtime.Send(pid, A(Stop));
        Require((await Receive(context)).Equals(Tuple(
            A(Down),
            reference,
            A(Process),
            pid,
            A(Normal)
        )));
        Require(context.Mailbox.Count == 0);
    }

    internal static async Task Metadata()
    {
        await using var runtime = new ProcessRuntime(1);
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Term bad = List(A(Invalid));
            Term node = A(runtime.Node);
            Term module = A(WorkerModule);
            Term function = A(Worker);
            Term fun = await Call(
                context,
                MakeFun,
                module,
                function,
                I(0)
            );
            const string spawn = ProcessSpawnOptionNames.Function;
            const string request = ProcessSpawnRequestNames.Function;
            await FailureFrame(
                context,
                spawn,
                [I(42), function, Nil.Value, bad],
                0,
                true
            );
            await FailureFrame(
                context,
                spawn,
                [node, I(42), function, Nil.Value, bad],
                13517,
                false
            );
            await FailureFrame(
                context,
                spawn,
                [node, module, function, Nil.Value, bad],
                13508,
                true
            );
            await FailureFrame(
                context,
                spawn,
                [fun, bad],
                13508,
                true
            );
            await FailureFrame(
                context,
                spawn,
                [node, fun, bad],
                13508,
                true
            );
            await FailureFrame(
                context,
                spawn,
                [I(42), bad],
                13517,
                false
            );
            await FailureFrame(
                context,
                request,
                [fun, A(Invalid)],
                13508,
                true
            );
            await FailureFrame(
                context,
                request,
                [node, fun, A(Invalid)],
                13514,
                false
            );
            await FailureFrame(
                context,
                request,
                [module, function, Nil.Value, A(Invalid)],
                13520,
                true
            );
            await FailureFrame(
                context,
                request,
                [node, module, function, Nil.Value, A(Invalid)],
                13508,
                true
            );
            Term pair = Tuple(module, function);
            await FailureFrame(
                context,
                spawn,
                [pair, bad],
                0,
                true,
                List(
                    A(MinimumHeapFlagNames.Module),
                    A(Apply),
                    List(pair, Nil.Value),
                    bad
                )
            );

            return true;
        });
    }

    private static async Task FailureFrame(
        ProcessContext context,
        string function,
        Term[] args,
        int line,
        bool cause,
        Term? transformed = null
    )
    {
        try
        {
            await Call(context, function, args);
            throw new InvalidOperationException(SpawnPolicyNames.Failure);
        }
        catch (ErlangException error)
        {
            Require(error.ExplicitStackTrace && error.Reason.Equals(A(BadArgument)));
            var fields = new Dictionary<Term, Term>
            {
                [A(ProcessSpawnOptionNames.ErrorModule)] = A(ProcessSpawnOptionNames.ErrorFormatter)
            };
            if (cause) fields.Add(A(ProcessSpawnOptionNames.Cause), A(ProcessSpawnOptionNames.BadOption));
            Term info = Tuple(A(SpawnResourceValidationNames.ErrorInfo), new MapTerm(fields));
            Term location = line == 0 ? List(info) : List(Tuple(A(SpawnPolicyNames.File), String(Source)), Tuple(A(Line), I(line)), info);
            Term module = A(MinimumHeapFlagNames.Module);
            Term[] frames = Cons.Items(error.StackTraceTerm).ToArray();
            Require(frames[0].Equals(Tuple(
                module,
                A(function),
                transformed ?? Cons.From(args),
                location
            )));
            if (transformed is not null)
                Require(frames[1].Equals(Tuple(
                    module,
                    A(function),
                    I(2),
                    List(Tuple(A(SpawnPolicyNames.File), String(Source)), Tuple(A(Line), I(10778)))
                )));
        }
    }

    internal static async Task Concurrent()
    {
        await using var runtime = new ProcessRuntime(2);
        runtime.Modules.Register(
            WorkerModule,
            Worker,
            0,
            RunChild
        );
        await using var parent = new RuntimeNodeFoundationHostActor(runtime);
        await using var writer = new RuntimeNodeFoundationHostActor(runtime);
        var aliases = (System.Collections.IDictionary)typeof(ProcessRuntime).GetField(Aliases, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(runtime)!;
        Term options = List(Tuple(A(MaxHeap), I(1000)), Tuple(A(ProcessSpawnOptionNames.Monitor), List(Tuple(A(Alias), A(Explicit)))));

        async Task<bool> Attempt(ProcessContext context)
        {
            Require(aliases.Count == 0);
            Term result;
            try
            {
                result = await Launch(
                    context,
                    ProcessSpawnOptionNames.Function,
                    4,
                    Nil.Value,
                    options
                );
            }
            catch (ErlangException error) when (error.Reason.Equals(A(BadArgument)))
            {
                Require(error.ExplicitStackTrace && aliases.Count == 0 && context.Mailbox.Count == 0);

                return false;
            }
            var (pid, reference) = await Child(context, result);
            Require(aliases.Count == 1);
            Require((await Call(context, Unalias, reference)).Equals(A(ErlangBooleanAtoms.True)));
            Term snapshot = await Call(
                context,
                ProcessInfo,
                pid,
                List(A(MinHeap), A(MaxHeap))
            );
            Require(Value(snapshot, MinHeap).Equals(I(233)));
            var maximum = (MapTerm)Value(snapshot, MaxHeap);
            Require(maximum.TryGet(A(Size), out Term? size) && I(1000).Equals(size));
            await Finish(context, pid, reference);
            Require(aliases.Count == 0);

            return true;
        }

        await parent.InvokeAsync(async context =>
        {
            Require(await Attempt(context));
            await Call(
                context,
                SystemFlag,
                A(MinHeap),
                I(2000)
            );
            Require(!await Attempt(context));
            await Call(
                context,
                SystemFlag,
                A(MinHeap),
                I(233)
            );

            return true;
        });
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var changing = writer.InvokeAsync(async context =>
        {
            await start.Task.WaitAsync(MinimumHeapFlagNames.Timeout);
            for (int i = 0; i < 256; i++)
            {
                await Call(
                    context,
                    SystemFlag,
                    A(MinHeap),
                    I(i % 2 == 0 ? 2000 : 233)
                );
                await Task.Yield();
            }

            return true;
        });
        var spawning = parent.InvokeAsync(async context =>
        {
            start.SetResult();
            for (int i = 0; i < 64; i++)
            {
                await Attempt(context);
                await Task.Yield();
            }

            return true;
        });
        await Task.WhenAll(changing, spawning).WaitAsync(MinimumHeapFlagNames.Timeout);
    }

    private static ValueTask<Term> Call(ProcessContext context, string function, params Term[] args)
        => context.Runtime.Modules.Call(
            context,
            MinimumHeapFlagNames.Module,
            function,
            args
        );

    private static async ValueTask<Term> Receive(ProcessContext context)
        => await context.ReceiveAsync<Term>(item => item, MinimumHeapFlagNames.Timeout) ?? throw new TimeoutException();

    private static Term Value(Term fields, string key)
        => Cons.Items(fields).Cast<TupleTerm>().Single(pair => pair.Items[0].Equals(A(key))).Items[1];

    private static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(SpawnPolicyNames.Failure);
    }
}
