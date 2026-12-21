using Erlang;
using static Erlang.Tests.DistributionStateNames;
using static Erlang.Tests.DistributionStateAccess;

namespace Erlang.Tests;

internal static class DistributionStateMfaContracts
{
    internal static bool Owns(string module, string function, int arity)
        => module == ModuleName && (function == CreationFunction && arity == 0 || function == AbortFunction && arity == 2);

    internal static Task Run(string function) => function switch
    {
        CreationFunction => Creation(),
        AbortFunction => AbortPending(),
        _ => throw new ArgumentOutOfRangeException(nameof(function))
    };

    private static async Task Creation()
    {
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        DistributionStateAccess.Check(!runtime.IsDistributionAlive);
        Term value = await actor.InvokeAsync(async context => await runtime.Modules.Call(context, ModuleName, CreationFunction));
        DistributionStateAccess.Check(value.Equals(DistributionStateAtoms.Undefined));
        DistributionStateAccess.Check(runtime.Node == ProcessNodeDefaults.Local);
    }

    private static async Task AbortPending()
    {
        await using var runtime = new ProcessRuntime();
        await using var actor = new RuntimeNodeFoundationHostActor(runtime);
        Term first = await actor.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            ModuleName,
            NewConnection,
            DistributionStateAtoms.Remote
        ));
        using DistributionPendingLease initial = runtime.DistributionPending.Acquire(first);
        DistributionStateAccess.Check(initial.Snapshot().State == DistributionPendingState.Pending);
        DistributionStateAccess.Check((await Abort(
            actor,
            runtime,
            DistributionStateAtoms.Remote,
            first
        )).Equals(DistributionStateAtoms.True));
        DistributionStateAccess.Check(initial.Snapshot().State == DistributionPendingState.Idle);
        DistributionStateAccess.Check((await Abort(
            actor,
            runtime,
            DistributionStateAtoms.Remote,
            first
        )).Equals(DistributionStateAtoms.True));
        Term current = await actor.InvokeAsync(async context => await runtime.Modules.Call(
            context,
            ModuleName,
            NewConnection,
            DistributionStateAtoms.Remote
        ));
        using DistributionPendingLease retained = runtime.DistributionPending.Acquire(current);
        DistributionStateAccess.Check((await Abort(
            actor,
            runtime,
            DistributionStateAtoms.Remote,
            first
        )).Equals(DistributionStateAtoms.True));
        DistributionStateAccess.Check(retained.Snapshot().State == DistributionPendingState.Pending);
        await RejectBadArgument(
            actor,
            runtime,
            Term.I(InvalidNodeInteger),
            current
        );
        DistributionStateAccess.Check((await Abort(
            actor,
            runtime,
            DistributionStateAtoms.Remote,
            current
        )).Equals(DistributionStateAtoms.True));
        DistributionStateAccess.Check(retained.Snapshot().State == DistributionPendingState.Idle);
    }
}
