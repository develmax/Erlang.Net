namespace Erlang.Tests;

internal static class MessageQueuePolicyChecks
{
    private static Term Option(Term mode) => Term.Tuple(Term.A(MessageQueuePolicyNames.Flag), mode);

    private static ValueTask<Term> Call(ProcessContext context, string function, params Term[] arguments)
        => context.Runtime.Modules.Call(
            context,
            ErlangModuleNames.Module,
            function,
            arguments
        );

    private static ValueTask<Term> Change(ProcessContext context, string mode)
        => Call(
            context,
            ErlangModuleNames.ProcessFlag,
            Term.A(MessageQueuePolicyNames.Flag),
            Term.A(mode)
        );

    private static Term Info(string mode) => Term.Tuple(Term.A(MessageQueuePolicyNames.Flag), Term.A(mode));

    internal static async Task Flags()
    {
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context =>
        {
            Require((await Call(context, MessageQueuePolicyNames.SystemInfo, Term.A(MessageQueuePolicyNames.Flag))).Equals(Term.A(MessageQueuePolicyNames.On)));
            Require((await Call(
                context,
                MessageQueuePolicyNames.Info,
                context.Self,
                Term.A(MessageQueuePolicyNames.Flag)
            )).Equals(Info(MessageQueuePolicyNames.On)));
            runtime.Send(context.Self, Term.A(MessageQueuePolicyNames.First));
            runtime.Send(context.Self, Term.A(MessageQueuePolicyNames.Second));
            Require((await Change(context, MessageQueuePolicyNames.Off)).Equals(Term.A(MessageQueuePolicyNames.On)));
            Require((await Change(context, MessageQueuePolicyNames.Off)).Equals(Term.A(MessageQueuePolicyNames.Off)));
            Require((await context.ReceiveAsync<Term>(value => value.Equals(Term.A(MessageQueuePolicyNames.Second)) ? value : null, MessageQueuePolicyNames.Deadline))!.Equals(Term.A(MessageQueuePolicyNames.Second)));
            Require((await Change(context, MessageQueuePolicyNames.On)).Equals(Term.A(MessageQueuePolicyNames.Off)));
            Require((await context.ReceiveAsync<Term>(value => value, MessageQueuePolicyNames.Deadline))!.Equals(Term.A(MessageQueuePolicyNames.First)));
            Require((await Call(
                context,
                MessageQueuePolicyNames.Info,
                context.Self,
                Term.A(MessageQueuePolicyNames.Flag)
            )).Equals(Info(MessageQueuePolicyNames.On)));

            return true;
        });
    }

    internal static async Task Spawn()
    {
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async owner =>
        {
            _ = await Change(owner, MessageQueuePolicyNames.Off);
            foreach (bool request in new[] { false, true })
            {
                await Child(
                    owner,
                    request,
                    Nil.Value,
                    MessageQueuePolicyNames.On
                );
                await Child(
                    owner,
                    request,
                    Term.List(Option(Term.A(MessageQueuePolicyNames.Off))),
                    MessageQueuePolicyNames.Off
                );
                await Child(
                    owner,
                    request,
                    Term.List(Option(Term.A(MessageQueuePolicyNames.Off)), Option(Term.A(MessageQueuePolicyNames.On))),
                    MessageQueuePolicyNames.On
                );
            }

            return true;
        });
    }

    private static async Task Child(
        ProcessContext owner,
        bool request,
        Term options,
        string expected
    )
    {
        var entered = new TaskCompletionSource<ProcessContext>(TaskCreationOptions.RunContinuationsAsynchronously);
        var first = new TaskCompletionSource<Term>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var unwind = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var function = new FunctionTerm(
            0,
            async (execution, _) =>
        {
            var child = (ProcessContext)execution;
            entered.TrySetResult(child);
            try
            {
                first.TrySetResult(await Call(
                    child,
                    MessageQueuePolicyNames.Info,
                    child.Self,
                    Term.A(MessageQueuePolicyNames.Flag)
                ));
                await release.Task.WaitAsync(child.Cancellation);

                return Nil.Value;
            }
            catch (Exception failure)
            {
                first.TrySetException(failure);
                throw;
            }
            finally
            {
                unwind.TrySetResult();
            }
        }
        );
        ProcessContext? target = null;
        ReferenceTerm? reference = null;
        try
        {
            Term result = await Call(
                owner,
                request ? MessageQueuePolicyNames.Request : MessageQueuePolicyNames.Spawn,
                function,
                Cons.From(Cons.Items(options).Append(Term.A(MessageQueuePolicyNames.Monitor)))
            );
            reference = request ? (ReferenceTerm)result : (ReferenceTerm)((TupleTerm)result).Items[1];
            target = await entered.Task.WaitAsync(MessageQueuePolicyNames.Deadline);
            Require((await first.Task.WaitAsync(MessageQueuePolicyNames.Deadline)).Equals(Info(expected)) && !unwind.Task.IsCompleted);
            Require((await Call(
                owner,
                MessageQueuePolicyNames.Info,
                target.Self,
                Term.A(MessageQueuePolicyNames.Flag)
            )).Equals(Info(expected)));
            if (request)
            {
                Term? reply = await owner.ReceiveAsync<Term>(
                    term => term is TupleTerm { Items.Count: 4 } tuple
                    && tuple.Items[0].Equals(Term.A(MessageQueuePolicyNames.Reply)) && tuple.Items[1].Equals(reference) ? term : null,
                    MessageQueuePolicyNames.Deadline
                );
                Require(reply!.Equals(Term.Tuple(
                    Term.A(MessageQueuePolicyNames.Reply),
                    reference,
                    Term.A(MessageQueuePolicyNames.Success),
                    target.Self
                )));
            }
        }
        finally
        {
            release.TrySetResult();
            if (target is not null)
            {
                await unwind.Task.WaitAsync(MessageQueuePolicyNames.Deadline);
                Term? down = await owner.ReceiveAsync<Term>(
                    term => term is TupleTerm { Items.Count: 5 } tuple
                    && tuple.Items[0].Equals(Term.A(MessageQueuePolicyNames.Down)) && tuple.Items[1].Equals(reference) ? term : null,
                    MessageQueuePolicyNames.Deadline
                );
                Require(down!.Equals(Term.Tuple(
                    Term.A(MessageQueuePolicyNames.Down),
                    reference!,
                    Term.A(ProcessMonitorKinds.Process),
                    target.Self,
                    Term.A(ProcessExitReasons.Normal)
                )));
                Require(!owner.Runtime.IsAlive(target.Self));
            }
        }
    }

    internal static async Task Invalid()
    {
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async owner =>
        {
            foreach (Term value in new Term[] { Term.I(1), Term.A(MessageQueuePolicyNames.Invalid), Nil.Value })
            {
                bool refused = false;
                try
                {
                    _ = await Call(
                        owner,
                        ErlangModuleNames.ProcessFlag,
                        Term.A(MessageQueuePolicyNames.Flag),
                        value
                    );
                }
                catch (ErlangException error)
                {
                    refused = error.ExceptionClass == ErlangExceptionClasses.Error && error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument));
                }
                Require(refused);
            }
            int ran = 0;
            var callback = new FunctionTerm(0, (_, _) =>
 {
     Interlocked.Increment(ref ran);

     return ValueTask.FromResult<Term>(Nil.Value);
 });
            foreach (Term options in new Term[] {
                Term.List(Option(Term.I(1))), Term.List(Option(Term.A(MessageQueuePolicyNames.Invalid)), Option(Term.A(MessageQueuePolicyNames.Off))),
                Term.List(Option(Term.A(MessageQueuePolicyNames.On)), Option(Term.I(1))),
                new Cons(Option(Term.A(MessageQueuePolicyNames.On)), Term.I(1)) })
            {
                bool refused = false;
                try
                {
                    _ = await Call(
                        owner,
                        MessageQueuePolicyNames.Spawn,
                        callback,
                        options
                    );
                }
                catch (ErlangException error)
                {
                    refused = error.ExceptionClass == ErlangExceptionClasses.Error
                        && error.Reason.Equals(Term.A(ErlangErrorReasons.BadArgument));
                    var frame = (TupleTerm)Cons.Items(error.StackTraceTerm).First();
                    Require(frame.Items[2].Equals(Term.List(callback, options)));
                    Require(frame.Items[0].Equals(Term.A(ErlangModuleNames.Module)) && frame.Items[1].Equals(Term.A(MessageQueuePolicyNames.Spawn)));
                    // OTP 29.2.1 raises through the two-argument erlang.erl wrapper.
                    Term info = Term.Tuple(
                        Term.A(MessageQueuePolicyNames.ErrorInfo),
                        new MapTerm([
                            new(Term.A(ProcessSpawnOptionNames.ErrorModule), Term.A(ProcessSpawnOptionNames.ErrorFormatter)),
                            new(Term.A(ProcessSpawnOptionNames.Cause), Term.A(ProcessSpawnOptionNames.BadOption))
                        ])
                    );
                    Require(frame.Items[3].Equals(Term.List(
                        Term.Tuple(Term.A(SpawnPolicyNames.File), Term.String(SpawnPolicyNames.Source)),
                        Term.Tuple(Term.A(SpawnPolicyNames.Line), Term.I(13508)),
                        info
                    )));
                }
                Require(refused && ran == 0);
            }

            return true;
        });
        Require(MessageQueuePolicyAccess.RemoteMode(Term.List(Option(Term.A(MessageQueuePolicyNames.On)), Option(Term.A(MessageQueuePolicyNames.Off)))) == MessageQueuePolicyNames.OffEnum);
    }

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidOperationException(MessageQueuePolicyNames.Error);
    }
}
