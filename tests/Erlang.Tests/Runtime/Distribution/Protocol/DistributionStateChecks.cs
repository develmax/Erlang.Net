using Erlang;
using System.Numerics;
using static Erlang.Tests.DistributionStateNames;
using static Erlang.Tests.DistributionStateAccess;

namespace Erlang.Tests;

internal static class DistributionStateChecks
{
    internal static async Task PendingIdleStaleAndForeign()
    {
        await using var runtime = new ProcessRuntime();
        await using var foreign = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        await using var other = new RuntimeNodeFoundationHostActor(foreign);
        var table = runtime.DistributionPending;
        TupleTerm handle = table.BeginPending(DistributionStateAtoms.Remote);
        using DistributionPendingLease lease = table.Acquire(handle);
        DistributionStateAccess.Check((await Abort(
            actor,
            runtime,
            DistributionStateAtoms.Remote,
            handle
        )).Equals(DistributionStateAtoms.True));
        DistributionStateAccess.Check(lease.Snapshot().State == DistributionPendingState.Idle);
        DistributionStateAccess.Check((await Abort(
            actor,
            runtime,
            DistributionStateAtoms.Remote,
            handle
        )).Equals(DistributionStateAtoms.True));
        TupleTerm newer = table.BeginPending(DistributionStateAtoms.Remote);
        DistributionStateAccess.Check((await Abort(
            actor,
            runtime,
            DistributionStateAtoms.Remote,
            handle
        )).Equals(DistributionStateAtoms.True));
        using (DistributionPendingLease current = table.Acquire(newer))
            DistributionStateAccess.Check(current.Snapshot().State == DistributionPendingState.Pending);
        await RejectBadArgument(
            other,
            foreign,
            DistributionStateAtoms.Remote,
            newer
        );
        await RejectBadArgument(
            actor,
            runtime,
            DistributionStateAtoms.Other,
            newer
        );
        await RejectBadArgument(
            actor,
            runtime,
            Term.I(InvalidNodeInteger),
            DistributionStateAtoms.BadHandle
        );
        await RejectBadArgument(
            actor,
            runtime,
            DistributionStateAtoms.Remote,
            Term.Tuple(Term.I(0), DistributionStateAtoms.BadHandle)
        );
        var alias = Term.Tuple(
            new Integer(((Integer)newer.Items[0]).Value + (BigInteger.One << NativeSmallAliasBits)),
            newer.Items[1]
        );
        DistributionStateAccess.Check((await Abort(
            actor,
            runtime,
            DistributionStateAtoms.Remote,
            alias
        )).Equals(DistributionStateAtoms.True));
        using (DistributionPendingLease current = table.Acquire(newer))
            DistributionStateAccess.Check(current.Snapshot().State == DistributionPendingState.Idle);
    }

    internal static async Task CreationAndConnected()
    {
        await using (var fresh = new ProcessRuntime())
        await using (var actor = new RuntimeNodeFoundationHostActor(fresh))
            DistributionStateAccess.Check((await actor.InvokeAsync(async context => await fresh.Modules.Call(context, ModuleName, CreationFunction))).Equals(DistributionStateAtoms.Undefined));
        await using (var configured = new ProcessRuntime(node: ConfiguredNode))
        await using (var actor = new RuntimeNodeFoundationHostActor(configured))
        {
            DistributionStateAccess.Check(configured.Node == ProcessNodeDefaults.Local && !configured.IsDistributionAlive);
            DistributionStateAccess.Check((await actor.InvokeAsync(async context => await configured.Modules.Call(context, ModuleName, CreationFunction))).Equals(DistributionStateAtoms.Undefined));
        }
        await using var fixture = await DistributionLifecycleHostFixture.Create();
        ProcessRuntime runtime = fixture.Runtime;
        DistributionLifecycleHostConnection connection = fixture.Connection;
        Term result = await fixture.Producer.InvokeAsync(async context => await runtime.Modules.Call(context, ModuleName, CreationFunction));
        DistributionStateAccess.Check(result is Integer integer && integer.Value == fixture.Producer.Process.Pid.Creation && integer.Value > 0 && integer.Value <= uint.MaxValue);
        using DistributionPendingLease state = runtime.DistributionPending.Acquire(connection.Host);
        DistributionStateAccess.Check(state.Snapshot().State == DistributionPendingState.Connected);
        Atom node = Term.A(connection.Remote.Node);
        DistributionStateAccess.Check((await Abort(
            fixture.Producer,
            runtime,
            node,
            connection.Host
        )).Equals(DistributionStateAtoms.False));
        DistributionStateAccess.Check(state.Snapshot().State == DistributionPendingState.Connected);
        var handle = (TupleTerm)connection.Host;
        var stale = Term.Tuple(new Integer((((Integer)handle.Items[0]).Value + 1) & ConnectionMask), handle.Items[1]);
        DistributionStateAccess.Check((await Abort(
            fixture.Producer,
            runtime,
            node,
            stale
        )).Equals(DistributionStateAtoms.True));
        DistributionStateAccess.Check(state.Snapshot().State == DistributionPendingState.Connected);
    }

    internal static async Task RealExitingTransition()
    {
        await using var fixture = await DistributionLifecycleHostFixture.Create();
        ProcessRuntime runtime = fixture.Runtime;
        DistributionLifecycleHostConnection connection = fixture.Connection;
        using DistributionPendingLease state = runtime.DistributionPending.Acquire(connection.Host);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<Term> held = connection.Controller.InvokeAsync(async context =>
        {
            Term result = DistributionInputAdapter.PutData(context, connection.Opaque, new BitString(new byte[] { InvalidPacketHeader }));
            entered.TrySetResult();
            await release.Task.WaitAsync(Deadline);

            return result;
        });
        try
        {
            await entered.Task.WaitAsync(Deadline);
            DistributionStateAccess.Check(state.Snapshot().State == DistributionPendingState.Exiting);
            DistributionStateAccess.Check((await Abort(
                fixture.Producer,
                runtime,
                Term.A(connection.Remote.Node),
                connection.Host
            )).Equals(DistributionStateAtoms.True));
            DistributionStateAccess.Check(state.Snapshot().State == DistributionPendingState.Exiting);
        }
        finally
        {
            release.TrySetResult();
            DistributionStateAccess.Check((await held.WaitAsync(Deadline)).Equals(DistributionStateAtoms.Ok));
        }
        Task<bool> checkpoint = connection.Controller.InvokeAsync(async context =>
        {
            _ = await context.ReceiveAsync<Term>(message => message, Deadline);

            return true;
        });
        await SettleKilled(checkpoint, connection.Controller.Process.Completion);
        DistributionStateAccess.Check(state.Snapshot().State == DistributionPendingState.Idle);
    }
}
