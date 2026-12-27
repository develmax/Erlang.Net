namespace Erlang.Tests;

internal static class ProcessInfoDefaultSubsetHostChecks
{
    internal static async Task Run()
    {
        await using var first = new ProcessRuntime(1);
        await using var second = new ProcessRuntime(1);
        var finishForeign = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var foreign = second.Spawn(async _ =>
        {
            await finishForeign.Task;

            return Nil.Value;
        });
        try
        {
            var actor = first.Spawn(async context =>
            {
                var label = Term.Tuple(Term.A("worker"), Term.I(17));
                var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var child = first.Spawn(
                    async owner =>
                {
                    await first.Modules.Call(
                        owner,
                        "erlang",
                        "put",
                        Term.A("$process_label"),
                        label
                    );
                    ready.SetResult();
                    await owner.ReceiveAsync(term => term, ProcessInfoDefaultSubsetHostNames.Deadline);

                    return Nil.Value;
                },
                    context
                );
                try
                {
                    await ready.Task.WaitAsync(ProcessInfoDefaultSubsetHostNames.Deadline);
                    Require((await QueryItem(context, child.Pid, "parent")).Equals(Term.Tuple(Term.A("parent"), context.Self)));
                    Require((await QueryItem(context, child.Pid, "label")).Equals(Term.Tuple(Term.A("label"), label)));
                }
                finally
                {
                    first.Send(child.Pid, Term.A("stop"));
                }
                await child.Completion.WaitAsync(ProcessInfoDefaultSubsetHostNames.Deadline);
                Term plain = await Query(context, context.Self);
                Term[] fields = Cons.Items(plain).ToArray();
                Require(Keys(fields).SequenceEqual(ProcessInfoDefaultHostNames.LogicalKeys.Skip(1)));
                Require((await QueryItem(context, context.Self, ProcessInfoNames.RegisteredName)).Equals(Nil.Value));
                foreach (string key in ProcessInfoDefaultHostNames.LogicalKeys.Skip(11).Take(3))
                    Require((await QueryItem(context, context.Self, key)).Equals(fields.Single(
                        field => Keys([field]).Single() == key)));
                first.Register(ProcessInfoDefaultSubsetHostNames.Registration, context.Self);
                fields = Cons.Items(await Query(context, context.Self)).ToArray();
                Require(Keys(fields).SequenceEqual(ProcessInfoDefaultHostNames.LogicalKeys));
                Require(fields[0].Equals(Term.Tuple(Term.A(ProcessInfoNames.RegisteredName),
                    Term.A(ProcessInfoDefaultSubsetHostNames.Registration))));
                var fixedLocal = new Pid(context.Self.Node, context.Self.Id, context.Self.Creation);
                Require(Keys(Cons.Items(await Query(context, fixedLocal))).SequenceEqual(ProcessInfoDefaultHostNames.LogicalKeys));
                await BadArgument(Query(context, Term.I(0)));
                await BadArgument(Query(context, foreign.Pid));
                await BadArgument(Query(context, new Pid(ProcessInfoDefaultHostNames.RemoteNode, context.Self.Id)));
                var stale = new Pid(context.Self.Node, context.Self.Id, unchecked(context.Self.Creation + 1));
                Require((await Query(context, stale)).Equals(Term.A(ProcessRegistryAtoms.Undefined)));
                var dead = first.Spawn(_ => ValueTask.FromResult<Term>(Nil.Value));
                await dead.Completion.WaitAsync(ProcessInfoDefaultSubsetHostNames.Deadline);
                Require((await Query(context, dead.Pid)).Equals(Term.A(ProcessRegistryAtoms.Undefined)));

                return Nil.Value;
            });
            Require((await actor.Completion.WaitAsync(ProcessInfoDefaultSubsetHostNames.Deadline)).Equals(Term.A(ProcessExitReasons.Normal)));
        }
        finally
        {
            finishForeign.TrySetResult();
        }
        await foreign.Completion.WaitAsync(ProcessInfoDefaultSubsetHostNames.Deadline);
        await SharedBinaryHeapChecks.Run();
        var observer = first.Spawn(async context =>
        {
            await first.Modules.Call(
                context,
                ErlangModuleNames.Module,
                "system_flag",
                Term.A("system_logger"),
                context.Self
            );
            await CheckLimit(context, false);
            await CheckLimit(context, true);

            return Nil.Value;
        });
        Require((await observer.Completion.WaitAsync(ProcessInfoDefaultSubsetHostNames.Deadline)).Equals(Term.A(ProcessExitReasons.Normal)));
    }

    private static async Task CheckLimit(ProcessContext observer, bool kill)
    {
        bool survived = false;
        var runtime = observer.Runtime;
        var (actor, reference) = runtime.SpawnMonitor(
            observer,
            async context =>
        {
            const System.Reflection.BindingFlags flags =
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var arena = typeof(ProcessContext).GetProperty("OwnedWords504", flags)!.GetValue(context)!;
            await runtime.Modules.Call(
                context,
                ErlangModuleNames.Module,
                "process_flag",
                Term.A("trap_exit"),
                Term.A("true")
            );
            var limit = new MapTerm(new Dictionary<Term, Term>
            {
                [Term.A("size")] = Term.I(1000),
                [Term.A("kill")] = Term.A(kill ? "true" : "false"),
                [Term.A("error_logger")] = Term.A(kill ? "false" : "true")
            });
            await runtime.Modules.Call(
                context,
                ErlangModuleNames.Module,
                "process_flag",
                Term.A("max_heap_size"),
                limit
            );
            using var lease = (IDisposable)arena.GetType().GetMethod("Allocate", flags)!.Invoke(arena, [2000])!;
            if (!kill)
                Require((await QueryItem(context, context.Self, "stack_size")).Equals(
                    Term.Tuple(Term.A("stack_size"), Term.I(2000))));
            await runtime.Modules.Call(context, ErlangModuleNames.Module, "garbage_collect");
            survived = true;

            return Nil.Value;
        }
        );
        var reason = await actor.Completion.WaitAsync(ProcessInfoDefaultSubsetHostNames.Deadline);
        Require(reason.Equals(Term.A(kill ? "killed" : ProcessExitReasons.Normal)) && survived != kill);
        if (!kill)
        {
            var notice = await observer.ReceiveAsync(term => term, ProcessInfoDefaultSubsetHostNames.Deadline);
            Require(notice is TupleTerm { Items: [Atom { Name: "log" }, Atom { Name: "error" }, _, var args, MapTerm] }
                && Cons.Items(args).First().Equals(actor.Pid)
                && CollectionDetailsChecks.HasLayout(Cons.Items(args).ElementAt(6)));
        }
        var down = await observer.ReceiveAsync(term => term, ProcessInfoDefaultSubsetHostNames.Deadline);
        Require(down is not null && down.Equals(Term.Tuple(
            Term.A("DOWN"),
            reference,
            Term.A("process"),
            actor.Pid,
            reason
        )));
    }

    private static ValueTask<Term> Query(ProcessContext context, Term target)
        => context.Runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            ProcessInfoNames.Function,
            target
        );

    private static ValueTask<Term> QueryItem(ProcessContext context, Term target, string key)
        => context.Runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            ProcessInfoNames.Function,
            target,
            Term.A(key)
        );

    private static IEnumerable<string> Keys(IEnumerable<Term> fields)
        => fields.Select(field => ((Atom)((TupleTerm)field).Items[0]).Name);

    private static async Task BadArgument(ValueTask<Term> operation)
    {
        try
        {
            await operation;
        }
        catch (ErlangException failure) when (failure.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument)))
        {
            return;
        }
        throw new InvalidOperationException(ProcessInfoDefaultSubsetHostNames.Failure);
    }

    private static void Require(bool condition)
    {
        if (!condition)
            throw new InvalidOperationException(ProcessInfoDefaultSubsetHostNames.Failure);
    }
}
