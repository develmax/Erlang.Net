namespace Erlang.Tests;

internal static class DebugDirtyRoutingChecks
{
    internal static async Task Run()
    {
        await using var runtime = new ProcessRuntime();
        await global::Erlang.Tests.PreparedBeamFixtureScope.RunAsync(
            runtime,
            (registry, scope) =>
        {
            var image = scope.Prepare(() => registry.PrepareBeam(DebugLocksAccess.Beam(), new BeamDependencySelection([DebugLocksNames.Runtime])));

            return ValueTask.FromResult<Action<ModuleRegistry>>(_ =>
            {
                DirtyNativeAccess.Require(image.NativePrimitiveExports.Count == 4 && registry.PublishPreparedBeam(image).Status == BeamPublicationStatus.Published);
                foreach (var entry in DebugLocksNames.Signatures)
                    DirtyNativeAccess.Require(ReferenceEquals(registry.SourceOwner(DebugLocksNames.Module, entry.Function, entry.Arity), image));
            });
        }
        );
        await using var held = new RuntimeNodeFoundationHostActor(runtime);
        await using var clear = new RuntimeNodeFoundationHostActor(runtime);
        await using var collect = new RuntimeNodeFoundationHostActor(runtime);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        Task<bool>? first = null;
        try
        {
            first = held.InvokeAsync(async context =>
         {
             await DirtyNativeAccess.Schedule(
                 context,
                 DirtyNativeTestNames.Cpu,
                 [],
                 (_, _) =>
    {
        entered.Set();
        DirtyNativeAccess.Require(release.Wait(DirtyNativeTestNames.Deadline));

        return Nil.Value;
    }
             );

             return true;
         });
            DirtyNativeAccess.Require(entered.Wait(DirtyNativeTestNames.Deadline));
            Task<Term> clearWork = await clear.Invoke(context => runtime.Modules.Call(context, DebugLocksNames.Module, DebugLocksNames.Clear).AsTask());
            Task<Term> collectWork = await collect.Invoke(context => runtime.Modules.Call(context, DebugLocksNames.Module, DebugLocksNames.Collect).AsTask());
            object state = DirtyNativeAccess.Snapshot(runtime);
            DirtyNativeAccess.Require(!clearWork.IsCompleted && !collectWork.IsCompleted && DirtyNativeAccess.Field<int>(state, DirtyNativeTestNames.Pending) == 2);
            release.Set();
            await first;
            DirtyNativeAccess.Require((await clearWork).Equals(Term.A(DebugLocksNames.Error)) && (await collectWork).Equals(Term.A(DebugLocksNames.Error)));
        }
        finally
        {
            release.Set();
            if (first is not null) await first;
        }
    }
}
