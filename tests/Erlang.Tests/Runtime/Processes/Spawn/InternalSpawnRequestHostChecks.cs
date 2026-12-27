using Erlang;
namespace Erlang.Tests;

internal static class InternalSpawnRequestHostChecks
{
    internal static async Task StatusAndOwner()
    {
        await using var runtime = new ProcessRuntime(1);
        await runtime.InitializeModulesAsync(_ => { });
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        var body = InternalSpawnRequestHostAccess.Body(runtime);
        await actor.InvokeAsync(async context =>
        {
            foreach (Term[] args in new[]{new Term[]{Term.I(17),Term.A(InternalSpawnRequestHostNames.Target),Nil.Value,Nil.Value},
                new Term[]{Term.A(InternalSpawnRequestHostNames.TargetModule),Term.A(InternalSpawnRequestHostNames.Target),new Cons(Term.I(1),Term.I(2)),Nil.Value}})
                InternalSpawnRequestHostAccess.Require((await body(context, args)).Equals(Term.A(InternalSpawnRequestHostNames.BadArgument)));
            Term[] invalid = InternalSpawnRequestHostAccess.Arguments(new Cons(Term.A(InternalSpawnRequestHostNames.Monitor), Term.I(2)));
            InternalSpawnRequestHostAccess.Require((await body(context, invalid)).Equals(Term.A(InternalSpawnRequestHostNames.BadOptions)));
            ReferenceTerm reference = (ReferenceTerm)await body(context, InternalSpawnRequestHostAccess.Arguments(Term.List(Term.I(17))));
            InternalSpawnRequestHostAccess.Require((await InternalSpawnRequestHostAccess.ErrorReply(context, reference)).Equals(Term.Tuple(
                Term.A(InternalSpawnRequestHostNames.Reply),
                reference,
                Term.A(InternalSpawnRequestHostNames.Error),
                Term.A(InternalSpawnRequestHostNames.BadOptions)
            )));
            var heapOption = Term.Tuple(Term.A(InternalSpawnRequestHostNames.MinimumHeap), Term.I(233));
            var accepted = (ReferenceTerm)await body(context, InternalSpawnRequestHostAccess.Arguments(Term.List(heapOption)));
            Term success = await InternalSpawnRequestHostAccess.ErrorReply(context, accepted);
            InternalSpawnRequestHostAccess.Require(success is TupleTerm
            {
                Items: [Atom { Name: InternalSpawnRequestHostNames.Reply }, _, Atom { Name: InternalSpawnRequestHostNames.Ok }, Pid]
            });

            return true;
        });
        await using var foreign = new ProcessRuntime(1);
        await foreign.InitializeModulesAsync(_ => { });
        await using var other = new RuntimeNodeFoundationHostActor(foreign);
        await other.InvokeAsync(async context =>
        {
            bool refused = false;
            try
            {
                await body(context, InternalSpawnRequestHostAccess.Arguments(Nil.Value));
            }
            catch (InvalidOperationException)
            {
                refused = true;
            }
            InternalSpawnRequestHostAccess.Require(refused);

            return true;
        });
    }

    internal static async Task Abandonment()
    {
        await using var runtime = new ProcessRuntime(1);
        var ready = new TaskCompletionSource<ProcessContext>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var observed = new TaskCompletionSource<Term>(TaskCreationOptions.RunContinuationsAsynchronously);
        await runtime.InitializeModulesAsync(registry => registry.Register(
            InternalSpawnRequestHostNames.TargetModule,
            InternalSpawnRequestHostNames.Target,
            0,
            async (context, _) =>
        {
            context.TrapExits = true;
            ready.TrySetResult(context);
            await release.Task.WaitAsync(context.Cancellation);
            Term? exit = await context.Mailbox.ReceiveAsync<Term>(term => term, InternalSpawnRequestHostNames.Deadline, context.Cancellation);
            observed.TrySetResult(exit!);

            return Nil.Value;
        }
        ));
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        var body = InternalSpawnRequestHostAccess.Body(runtime);
        ReferenceTerm reference = (ReferenceTerm)await actor.InvokeAsync(async context => await body(
            context,
            InternalSpawnRequestHostAccess.Arguments(
            Term.List(Term.A(InternalSpawnRequestHostNames.Link), Term.A(InternalSpawnRequestHostNames.Monitor)))
        ));
        ProcessContext child = await ready.Task.WaitAsync(InternalSpawnRequestHostNames.Deadline);
        await actor.InvokeAsync(async context =>
        {
            Term result = await runtime.Modules.Call(
                context,
                ErlangModuleNames.Module,
                ProcessSpawnRequestNames.AbandonFunction,
                reference
            );
            InternalSpawnRequestHostAccess.Require(result.Equals(Term.A(ErlangBooleanAtoms.False)));
            InternalSpawnRequestHostAccess.Require((await runtime.Modules.Call(
                context,
                ErlangModuleNames.Module,
                ProcessSpawnRequestNames.AbandonFunction,
                reference
            )).Equals(Term.A(ErlangBooleanAtoms.False)));
            Term? reply = await context.ReceiveAsync<Term>(item => item, InternalSpawnRequestHostNames.Deadline);
            InternalSpawnRequestHostAccess.Require(Term.Tuple(
                Term.A(InternalSpawnRequestHostNames.Reply),
                reference,
                Term.A(InternalSpawnRequestHostNames.Ok),
                child.Self
            ).Equals(reply));

            return true;
        });
        runtime.Send(child.Self, Term.A(SpawnRequestHostParameters.Release));
        release.TrySetResult();
        InternalSpawnRequestHostAccess.Require(Term.A(SpawnRequestHostParameters.Release).Equals(await observed.Task.WaitAsync(InternalSpawnRequestHostNames.Deadline)));
        await actor.InvokeAsync(async context =>
        {
            var down = await context.ReceiveAsync<Term>(item => item, InternalSpawnRequestHostNames.Deadline);
            InternalSpawnRequestHostAccess.Require(Term.Tuple(
                Term.A(ConnectedSpawnHostNames.Down),
                reference,
                Term.A(ProcessMonitorKinds.Process),
                child.Self,
                Term.A(ProcessExitReasons.Normal)
            ).Equals(down));
            InternalSpawnRequestHostAccess.Require(context.Mailbox.Count == 0);

            return true;
        });
    }

    internal static async Task OwnerDeath()
    {
        await using var runtime = new ProcessRuntime(1);
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var observed = new TaskCompletionSource<Term>(TaskCreationOptions.RunContinuationsAsynchronously);
        await runtime.InitializeModulesAsync(registry => registry.Register(
            InternalSpawnRequestHostNames.TargetModule,
            InternalSpawnRequestHostNames.Target,
            0,
            async (context, _) =>
        {
            context.TrapExits = true;
            ready.TrySetResult();
            Term? exit = await context.Mailbox.ReceiveAsync<Term>(term => term, InternalSpawnRequestHostNames.Deadline, context.Cancellation);
            observed.TrySetResult(exit!);

            return Nil.Value;
        }
        ));
        var body = InternalSpawnRequestHostAccess.Body(runtime);
        ProcessHandle owner = runtime.Spawn(async context =>
        {
            await body(
                context,
                InternalSpawnRequestHostAccess.Arguments(Term.List(Term.A(InternalSpawnRequestHostNames.Link), Term.A(InternalSpawnRequestHostNames.Monitor)))
            );
            await ready.Task.WaitAsync(context.Cancellation);
            context.Exit(Term.A(InternalSpawnRequestHostNames.OwnerDeath));

            return Nil.Value;
        });
        await owner.Completion.WaitAsync(InternalSpawnRequestHostNames.Deadline);
        InternalSpawnRequestHostAccess.Require((await observed.Task.WaitAsync(InternalSpawnRequestHostNames.Deadline)).Equals(Term.Tuple(
            Term.A(InternalSpawnRequestHostNames.Exit), owner.Pid, Term.A(InternalSpawnRequestHostNames.OwnerDeath))));
    }
}
