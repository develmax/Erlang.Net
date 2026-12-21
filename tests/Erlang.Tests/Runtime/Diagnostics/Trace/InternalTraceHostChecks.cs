namespace Erlang.Tests;

internal static class InternalTraceHostChecks
{
    private static void Require(bool value) => InternalTraceHostAccess.Require(value);

    internal static async Task Events()
    {
        await using var runtime = new ProcessRuntime(2);
        await runtime.InitializeModulesAsync(registry =>
        {
            RuntimeBootstrapInternalTrace425.Register(runtime, registry);
            RuntimeBootstrapInternalTrace425.Register(runtime, registry);
        });
        await using var control = new RuntimeNodeFoundationHostActor(runtime);
        await using var one = new RuntimeNodeFoundationHostActor(runtime);
        await using var two = new RuntimeNodeFoundationHostActor(runtime);
        await using var target = new RuntimeNodeFoundationHostActor(runtime);
        ProcessContext first = await one.Ready, second = await two.Ready, source = await target.Ready;
        Term a = await InternalTraceHostAccess.Create(control, first.Self), b = await InternalTraceHostAccess.Create(control, second.Self);
        foreach (Term session in new[] { a, b })
            Require((await InternalTraceHostAccess.Call(
                control,
                InternalTraceHostNames.Trace,
                session,
                source.Self,
                Term.A(InternalTraceHostNames.True),
                Term.List(Term.A(InternalTraceHostNames.Send))
            )).Equals(Term.I(1)));
        Require((await control.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            InternalTraceHostNames.Runtime,
            InternalTraceHostNames.Info,
            source.Self,
            Term.A(InternalTraceHostNames.Flags)
        ))).Equals(Term.Tuple(Term.A(InternalTraceHostNames.Flags), Nil.Value)));
        Term firstMessage = Term.A(InternalTraceHostNames.First);
        await target.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            InternalTraceHostNames.Runtime,
            InternalTraceHostNames.Send,
            first.Self,
            firstMessage
        ));
        Term expected = Term.Tuple(
            Term.A(InternalTraceHostNames.Message),
            source.Self,
            Term.A(InternalTraceHostNames.Send),
            firstMessage,
            first.Self
        );
        Require((await InternalTraceHostAccess.ReceiveTrace(one, InternalTraceHostNames.Deadline))!.Equals(expected));
        Require((await InternalTraceHostAccess.ReceiveTrace(two, InternalTraceHostNames.Deadline))!.Equals(expected));
        Require((await InternalTraceHostAccess.Call(control, InternalTraceHostNames.Destroy, a)).Equals(Term.A(InternalTraceHostNames.True)));
        Require((await InternalTraceHostAccess.Call(control, InternalTraceHostNames.Destroy, a)).Equals(Term.A(InternalTraceHostNames.False)));
        Term next = Term.A(InternalTraceHostNames.Second);
        await target.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            InternalTraceHostNames.Runtime,
            InternalTraceHostNames.Send,
            first.Self,
            next
        ));
        Require(await InternalTraceHostAccess.ReceiveTrace(one, TimeSpan.Zero) is null);
        Require((await InternalTraceHostAccess.ReceiveTrace(two, InternalTraceHostNames.Deadline))!.Equals(
            Term.Tuple(
                Term.A(InternalTraceHostNames.Message),
                source.Self,
                Term.A(InternalTraceHostNames.Send),
                next,
                first.Self
            )));
        Require((await InternalTraceHostAccess.Call(control, InternalTraceHostNames.Destroy, b)).Equals(Term.A(InternalTraceHostNames.True)));
        Require(InternalTraceHostAccess.SessionCount(runtime) == 0);
    }

    internal static async Task Calls()
    {
        await using var runtime = new ProcessRuntime(2);
        await runtime.InitializeModulesAsync(registry => RuntimeBootstrapInternalTrace425.Register(runtime, registry));
        await using var control = new RuntimeNodeFoundationHostActor(runtime);
        await using var one = new RuntimeNodeFoundationHostActor(runtime);
        await using var two = new RuntimeNodeFoundationHostActor(runtime);
        await using var target = new RuntimeNodeFoundationHostActor(runtime);
        ProcessContext first = await one.Ready, second = await two.Ready, source = await target.Ready;
        Term a = await InternalTraceHostAccess.Create(control, first.Self), b = await InternalTraceHostAccess.Create(control, second.Self);
        Term mfa = Term.Tuple(Term.A(InternalTraceHostNames.Runtime), Term.A(InternalTraceHostNames.Abs), Term.I(1));
        Term match = Term.List(Term.Tuple(
            Term.A(InternalTraceHostNames.Wildcard),
            Nil.Value,
            Term.List(Term.Tuple(Term.A(InternalTraceHostNames.ReturnTrace)))
        ));
        foreach (Term session in new[] { a, b })
        {
            Require((await InternalTraceHostAccess.Call(
                control,
                InternalTraceHostNames.Trace,
                session,
                source.Self,
                Term.A(InternalTraceHostNames.True),
                Term.List(Term.A(InternalTraceHostNames.Call))
            )).Equals(Term.I(1)));
            Require((await InternalTraceHostAccess.Call(
                control,
                InternalTraceHostNames.Pattern,
                session,
                mfa,
                match,
                Nil.Value
            )).Equals(Term.I(1)));
        }
        Require((await target.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            InternalTraceHostNames.Runtime,
            InternalTraceHostNames.Abs,
            Term.I(-9)
        ))).Equals(Term.I(9)));
        foreach (var tracer in new[] { one, two })
        {
            Require((await InternalTraceHostAccess.ReceiveTrace(tracer, InternalTraceHostNames.Deadline))!.Equals(
                Term.Tuple(
                    Term.A(InternalTraceHostNames.Message),
                    source.Self,
                    Term.A(InternalTraceHostNames.Call),
                    Term.Tuple(Term.A(InternalTraceHostNames.Runtime), Term.A(InternalTraceHostNames.Abs), Term.List(Term.I(-9)))
                )));
            Require((await InternalTraceHostAccess.ReceiveTrace(tracer, InternalTraceHostNames.Deadline))!.Equals(
                Term.Tuple(
                    Term.A(InternalTraceHostNames.Message),
                    source.Self,
                    Term.A(InternalTraceHostNames.Return),
                    mfa,
                    Term.I(9)
                )));
        }
        await InternalTraceHostAccess.Call(control, InternalTraceHostNames.Destroy, a);
        await InternalTraceHostAccess.Call(control, InternalTraceHostNames.Destroy, b);
    }

    internal static async Task Lifetime()
    {
        var runtime = new ProcessRuntime();
        RuntimeNodeFoundationHostActor? actor = null;
        try
        {
            await runtime.InitializeModulesAsync(registry => RuntimeBootstrapInternalTrace425.Register(runtime, registry));
            actor = new RuntimeNodeFoundationHostActor(runtime);
            var dropped = await InternalTraceHostAccess.CreateWeak(actor);
            await actor.Invoke(_ => true); // Release the actor loop's preceding command graph.
            for (int index = 0; index < 20 && InternalTraceHostAccess.SessionCount(runtime) != 0; index++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                await Task.Delay(10);
            }
            Require(!dropped.Resource.TryGetTarget(out _) && InternalTraceHostAccess.SessionCount(runtime) == 0);
            bool stale = false;
            try
            {
                await InternalTraceHostAccess.Call(actor, InternalTraceHostNames.Destroy, dropped.Weak);
            }
            catch (ErlangException error)
            {
                stale = error.Reason.Equals(Term.A(InternalTraceHostNames.BadArgument));
            }
            Require(stale);
            Term retained = await InternalTraceHostAccess.Create(actor, Term.A(InternalTraceHostNames.Undefined));
            Require(InternalTraceHostAccess.SessionCount(runtime) == 1);
            await actor.DisposeAsync();
            actor = null;
            await runtime.DisposeAsync();
            Require(InternalTraceHostAccess.SessionCount(runtime) == 0 && retained is TupleTerm);
        }
        finally
        {
            if (actor is not null) await actor.DisposeAsync();
            await runtime.DisposeAsync();
        }
    }
}
