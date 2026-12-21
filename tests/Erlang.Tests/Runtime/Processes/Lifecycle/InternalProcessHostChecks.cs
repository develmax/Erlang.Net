using Erlang;
namespace Erlang.Tests;

internal static class InternalProcessHostChecks
{
    internal static async Task StateAndReplies()
    {
        await using var runtime = new ProcessRuntime(2);
        await runtime.InitializeModulesAsync(_ => { });
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await using var target = new InternalProcessHostTarget(runtime);
        ProcessContext targetContext = await target.Ready;
        await actor.InvokeAsync(async context =>
        {
            var group2 = InternalProcessHostAccess.Body(runtime, InternalProcessHostNames.Leader, 2);
            var group3 = InternalProcessHostAccess.Body(runtime, InternalProcessHostNames.Leader, 3);
            InternalProcessHostAccess.Require((await group2(context, new Term[] { context.Self, context.Self })).Equals(Term.A(InternalProcessHostNames.True)));
            ReferenceTerm id = runtime.MakeReference();
            for (int i = 0; i < 2; i++)
                InternalProcessHostAccess.Require((await group3(context, new Term[] { context.Self, context.Self, id })).Equals(Term.A(InternalProcessHostNames.Ok)));
            for (int i = 0; i < 2; i++)
                InternalProcessHostAccess.Require((await InternalProcessHostAccess.Reply(context, id)).Equals(Term.A(InternalProcessHostNames.True)));
            InternalProcessHostAccess.Require(runtime.GetGroupLeader(context).Equals(context.Self));
            var flag = InternalProcessHostAccess.Body(runtime, InternalProcessHostNames.Flag, 3);
            InternalProcessHostAccess.Require((await InternalProcessHostAccess.Resolve(context, flag(context, new Term[] { targetContext.Self, Term.A(InternalProcessHostNames.SaveCalls), Term.I(4) }))).Equals(Term.I(0)));
            InternalProcessHostAccess.Require((await InternalProcessHostAccess.Resolve(context, flag(context, new Term[] { targetContext.Self, Term.A(InternalProcessHostNames.SaveCalls), Term.I(0) }))).Equals(Term.I(4)));
            var display = InternalProcessHostAccess.Body(runtime, InternalProcessHostNames.Display, 2);
            InternalProcessHostAccess.Require((await display(context, new Term[] { Term.A(InternalProcessHostNames.Bad), Term.A(InternalProcessHostNames.Bad) })).Equals(Term.A(InternalProcessHostNames.BadOption)));
            InternalProcessHostAccess.Require((await InternalProcessHostAccess.Resolve(context, display(context, new Term[] { targetContext.Self, Term.A(InternalProcessHostNames.Backtrace) }))).Equals(Term.A(InternalProcessHostNames.True)));

            return true;
        });
    }

    internal static async Task Suspension()
    {
        await using var runtime = new ProcessRuntime(2);
        await runtime.InitializeModulesAsync(_ => { });
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await using var target = new InternalProcessHostTarget(runtime);
        ProcessContext targetContext = await target.Ready;
        await actor.InvokeAsync(async context =>
        {
            var suspend = InternalProcessHostAccess.Body(runtime, InternalProcessHostNames.Suspend, 2);
            InternalProcessHostAccess.Require((await suspend(context, new Term[] { context.Self, Nil.Value })).Equals(Term.A(InternalProcessHostNames.BadArgument)));
            ReferenceTerm tag = runtime.MakeReference();
            InternalProcessHostAccess.Require((await suspend(context, new Term[] { targetContext.Self, Term.List(Term.Tuple(Term.A(InternalProcessHostNames.Asynchronous), tag)) })).Equals(Term.A(InternalProcessHostNames.True)));
            InternalProcessHostAccess.Require((await InternalProcessHostAccess.Reply(context, tag)).Equals(Term.A(InternalProcessHostNames.Suspended)));
            InternalProcessHostAccess.Require((await runtime.Modules.Call(
                context,
                InternalProcessHostNames.Erlang,
                InternalProcessHostNames.Resume,
                targetContext.Self
            )).Equals(Term.A(InternalProcessHostNames.True)));

            return true;
        });
    }

    internal static async Task OwnersAndMonitor()
    {
        await using var runtime = new ProcessRuntime();
        await runtime.InitializeModulesAsync(_ => { });
        await using var foreign = new ProcessRuntime();
        await foreign.InitializeModulesAsync(_ => { });
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await using var other = new RuntimeNodeFoundationHostActor(foreign);
        var monitor = InternalProcessHostAccess.Body(runtime, InternalProcessHostNames.Monitor, 1);
        await other.InvokeAsync(async context =>
        {
            bool refused = false;
            try
            {
                await monitor(context, new Term[] { Term.A(InternalProcessHostNames.Legacy) });
            }
            catch (InvalidOperationException)
            {
                refused = true;
            }
            InternalProcessHostAccess.Require(refused);

            return true;
        });
        await actor.InvokeAsync(async context =>
        {
            var configure = InternalProcessHostAccess.Body(runtime, InternalProcessHostNames.Monitor, 3);
            InternalProcessHostAccess.Require((await monitor(context, new Term[] { Term.A(InternalProcessHostNames.Legacy) })).Equals(Term.A(InternalProcessHostNames.Undefined)));
            InternalProcessHostAccess.Require((await configure(context, new Term[] { Term.A(InternalProcessHostNames.Legacy), Term.A(InternalProcessHostNames.Undefined), Nil.Value })).Equals(Term.A(InternalProcessHostNames.Undefined)));
            Term busy = Term.List(Term.A(InternalProcessHostNames.BusyPort));
            Term setting = Term.Tuple(context.Self, busy);
            InternalProcessHostAccess.Require((await configure(context, new Term[] { Term.A(InternalProcessHostNames.Legacy), context.Self, busy })).Equals(Term.A(InternalProcessHostNames.Undefined)));
            InternalProcessHostAccess.Require((await monitor(context, new Term[] { Term.A(InternalProcessHostNames.Legacy) })).Equals(setting));
            InternalProcessHostAccess.Require((await configure(context, new Term[] { Term.A(InternalProcessHostNames.Legacy), Term.A(InternalProcessHostNames.Undefined), Nil.Value })).Equals(setting));
            bool bad = false;
            try
            {
                await monitor(context, new Term[] { runtime.MakeReference() });
            }
            catch (ErlangException error)
            {
                bad = error.Reason.Equals(Term.A(InternalProcessHostNames.BadArgument));
            }
            InternalProcessHostAccess.Require(bad);

            return true;
        });
    }

    internal static async Task TerminationReplies()
    {
        await using var runtime = new ProcessRuntime(2);
        await runtime.InitializeModulesAsync(_ => { });
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await actor.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            InternalProcessHostNames.Erlang,
            InternalProcessHostNames.ProcessFlag,
            Term.A(InternalProcessHostNames.Scheduler),
            Term.I(1)
        ));
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var ready = new TaskCompletionSource<ProcessContext>(TaskCreationOptions.RunContinuationsAsynchronously);
        ProcessHandle target = runtime.Spawn(async context =>
        {
            await runtime.Modules.Call(
                context,
                InternalProcessHostNames.Erlang,
                InternalProcessHostNames.ProcessFlag,
                Term.A(InternalProcessHostNames.Scheduler),
                Term.I(2)
            );
            ready.TrySetResult(context);
            entered.Set();
            InternalProcessHostAccess.Require(release.Wait(InternalProcessHostNames.Deadline));
            context.Cancellation.ThrowIfCancellationRequested();

            return Nil.Value;
        });
        try
        {
            ProcessContext targetContext = await ready.Task.WaitAsync(InternalProcessHostNames.Deadline);
            InternalProcessHostAccess.Require(entered.Wait(InternalProcessHostNames.Deadline));
            await actor.InvokeAsync(async context =>
            {
                var flag = InternalProcessHostAccess.Body(runtime, InternalProcessHostNames.Flag, 3);
                var display = InternalProcessHostAccess.Body(runtime, InternalProcessHostNames.Display, 2);
                var group = InternalProcessHostAccess.Body(runtime, InternalProcessHostNames.Leader, 3);
                Term flagId = await flag(context, new Term[] { targetContext.Self, Term.A(InternalProcessHostNames.SaveCalls), Term.I(4) });
                Term displayId = await display(context, new Term[] { targetContext.Self, Term.A(InternalProcessHostNames.Backtrace) });
                ReferenceTerm groupId = runtime.MakeReference();
                await group(context, new Term[] { context.Self, targetContext.Self, groupId });
                InternalProcessHostAccess.Require(flagId is ReferenceTerm && displayId is ReferenceTerm);
                runtime.Exit(context, targetContext.Self, Term.A(InternalProcessHostNames.Kill));
                release.Set();
                foreach (var id in new[] { (ReferenceTerm)flagId, (ReferenceTerm)displayId, groupId })
                    InternalProcessHostAccess.Require((await InternalProcessHostAccess.Reply(context, id)).Equals(Term.A(InternalProcessHostNames.BadArgument)));

                return true;
            });
        }
        finally
        {
            release.Set();
            await target.Completion.WaitAsync(InternalProcessHostNames.Deadline);
        }
    }

}
