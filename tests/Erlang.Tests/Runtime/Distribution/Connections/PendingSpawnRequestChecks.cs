using static Erlang.Term;
using static Erlang.Tests.ConnectedSpawnHostNames;

namespace Erlang.Tests;

internal static class PendingSpawnRequestChecks
{
    internal static async Task Run()
    {
        await using var sender = new ConnectedSpawnHostEndpoint();
        await using var receiver = new ConnectedSpawnHostEndpoint();
        await sender.Initialize(NodeA);
        await receiver.Initialize(NodeB);
        await sender.Connect(receiver);
        await receiver.Connect(sender);
        await using var caller = new RuntimeNodeFoundationHostActor(sender.Runtime);
        var ready = new TaskCompletionSource<Pid>(TaskCreationOptions.RunContinuationsAsynchronously);
        var observed = new TaskCompletionSource<Term?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        receiver.Runtime.Modules.Register(
            TargetModule,
            TargetFunction,
            0,
            async (child, _) =>
        {
            child.TrapExits = true;
            ready.SetResult(child.Self);
            observed.SetResult(await child.ReceiveAsync<Term>(value => value, Deadline));
            await release.Task.WaitAsync(Deadline);

            return Nil.Value;
        }
        );

        for (int attempt = 0; attempt < SpawnRequestHostParameters.RaceAttempts; attempt++)
        {
            ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
            observed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            release = new(TaskCreationOptions.RunContinuationsAsynchronously);
            var reference = (ReferenceTerm)await caller.InvokeAsync(async context =>
                await sender.Runtime.Modules.Call(
                    context,
                    ConnectedSpawnHostNames.Erlang,
                    SpawnRequest,
                    A(receiver.Runtime.Node),
                    A(TargetModule),
                    A(TargetFunction),
                    Nil.Value,
                    List(A(Link), A(ConnectedSpawnHostNames.Monitor))
                ));
            await receiver.PutPacket(await sender.TakePacket());
            var pid = await ready.Task.WaitAsync(Deadline);
            var reply = await receiver.TakePacket();
            var watch = await receiver.Controller.Invoke(context => receiver.Runtime.Monitor(context, pid));
            // The real child has installed trap_exit. Hold the remote reply
            // until after the caller's abandonment, like the loopback probe.
            Term foreign = await sender.Controller.InvokeAsync(async context =>
                await sender.Runtime.Modules.Call(
                    context,
                    ConnectedSpawnHostNames.Erlang,
                    Abandon,
                    reference
                ));
            Require(foreign.Equals(A(ErlangBooleanAtoms.False)));
            await caller.InvokeAsync(async context =>
            {
                Term demonitor = await sender.Runtime.Modules.Call(
                    context,
                    ConnectedSpawnHostNames.Erlang,
                    ErlangModuleNames.Demonitor,
                    reference,
                    List(A(SpawnRequestHostParameters.MonitorInfoOption))
                );
                Require(demonitor.Equals(A(ErlangBooleanAtoms.False)));
                Require((await sender.Runtime.Modules.Call(
                    context,
                    ConnectedSpawnHostNames.Erlang,
                    Abandon,
                    reference
                )).Equals(A(ErlangBooleanAtoms.True)));
                Require((await sender.Runtime.Modules.Call(
                    context,
                    ConnectedSpawnHostNames.Erlang,
                    Abandon,
                    reference
                )).Equals(A(ErlangBooleanAtoms.False)));

                return true;
            });
            await sender.PutPacket(reply);
            await receiver.PutPacket(await sender.TakePacket());
            await receiver.PutPacket(await sender.TakePacket());
            Term? exit = await observed.Task.WaitAsync(Deadline);
            Require(Tuple(A(Exit), caller.Process.Pid, A(Abandoned)).Equals(exit));
            release.SetResult();
            await receiver.Controller.InvokeAsync(async context =>
            {
                var down = Tuple(
                    A(Down),
                    watch,
                    A(ProcessMonitorKinds.Process),
                    pid,
                    A(ProcessExitReasons.Normal)
                );
                Require(down.Equals(await context.ReceiveAsync<Term>(value => value.Equals(down) ? value : null, Deadline)));

                return true;
            });
            Require(!receiver.Runtime.IsAlive(pid));
            await caller.InvokeAsync(async context =>
            {
                Require(await context.ReceiveAsync<Term>(value => value, TimeSpan.Zero) is null);
                Require(context.Mailbox.Count == 0);

                return true;
            });
        }
    }

    private static void Require(bool value)
    {
        if (!value) throw new InvalidOperationException(Failure);
    }
}
