using System.Collections;
using System.Reflection;
using System.Runtime.ExceptionServices;

namespace Erlang.Tests;

internal static class ManagedCollectorPrestartChecks
{
    internal static async Task Run()
    {
        await using var runtime = new ProcessRuntime(maximumActorConcurrency: 1);
        await ManagedCollectorsAccess.Initialize(runtime);
        await using var owner = new RuntimeNodeFoundationHostActor(runtime);
        ProcessContext parent = await owner.Ready;
        object gate = ManagedCollectorsAccess.Field(runtime, ManagedCollectorPrestartNames.Gate)!;
        foreach (var item in new[]
        {
            (ManagedCollectorsNames.Literal, ManagedCollectorsNames.LiteralSlot),
            (ManagedCollectorsNames.Trace, ManagedCollectorsNames.TraceSlot)
        })
        {
            object? expectedSource = runtime.Modules.SourceOwner(item.Item1, ManagedCollectorsNames.Start, 0);
            ProcessHandle first;
            ProcessContext child;
            object slot;
            // Occupy the sole actual actor worker; source/trace preparation
            // can now run outside R while the collector genuinely cannot start.
            using var release = new ManualResetEventSlim();
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            ProcessHandle blocker = runtime.Spawn(context =>
            {
                entered.TrySetResult();
                if (!release.Wait(ManagedCollectorsNames.Deadline, context.Cancellation))
                    throw new TimeoutException();

                return ValueTask.FromResult<Term>(Nil.Value);
            });
            try
            {
                await entered.Task.WaitAsync(ManagedCollectorsNames.Deadline);
                first = ManagedCollectorsAccess.Spawn(runtime, parent, item.Item1);
                lock (gate)
                {
                    child = (ProcessContext)((IDictionary)ManagedCollectorsAccess.Field(
                        runtime, ManagedCollectorPrestartNames.Processes)!)[first.Pid]!;
                    slot = ManagedCollectorsAccess.Field(runtime, item.Item2)!;
                    ManagedCollectorsAccess.Require(!(bool)ManagedCollectorsAccess.Field(
                        child, ManagedCollectorPrestartNames.ExecutionStarted)!);
                    ManagedCollectorsAccess.Require(ReferenceEquals(
                        ManagedCollectorsAccess.Property(slot, ManagedCollectorsNames.Actor), child));
                    ManagedCollectorsAccess.Require(ReferenceEquals(
                        ManagedCollectorsAccess.Property(slot, ManagedCollectorsNames.Source),
                        expectedSource));
                    TerminateActual415(runtime, child);
                    RequireCleared(slot);
                }
            }
            finally
            {
                // Never leave the actual scheduler blocked after an assertion,
                // preparation failure, cancellation or timeout.
                release.Set();
                await blocker.Completion.WaitAsync(ManagedCollectorsNames.Deadline);
            }
            await first.Completion.WaitAsync(ManagedCollectorsNames.Deadline);
            await ((TaskCompletionSource)ManagedCollectorsAccess.Property(
                child, ManagedCollectorPrestartNames.Unwound)!).Task.WaitAsync(ManagedCollectorsNames.Deadline);
            ProcessHandle replacement = ManagedCollectorsAccess.Spawn(runtime, parent, item.Item1);
            ProcessContext replacementActor = await ManagedCollectorsAccess.Role(runtime, item.Item2);
            ManagedCollectorsAccess.Require(!replacement.Pid.Equals(first.Pid));
            lock (gate)
            {
                ManagedCollectorsAccess.Require(ReferenceEquals(
                    ManagedCollectorsAccess.Property(slot, ManagedCollectorsNames.Actor), replacementActor));
                TerminateActual415(runtime, replacementActor);
                RequireCleared(slot);
            }
            await replacement.Completion.WaitAsync(ManagedCollectorsNames.Deadline);
            await ((TaskCompletionSource)ManagedCollectorsAccess.Property(
                replacementActor, ManagedCollectorPrestartNames.Unwound)!).Task.WaitAsync(ManagedCollectorsNames.Deadline);
        }
    }

    private static void TerminateActual415(ProcessRuntime runtime, ProcessContext child)
    {
        MethodInfo terminate = typeof(ProcessRuntime).GetMethods(ManagedCollectorsNames.Members)
            .Single(method => method.Name == ManagedCollectorPrestartNames.Terminate
                && method.GetParameters().Length == ManagedCollectorPrestartNames.TerminateArguments);
        try
        {
            terminate.Invoke(runtime, [child, Term.A(ManagedCollectorPrestartNames.Reason), null, null]);
        }
        catch (TargetInvocationException failure) when (failure.InnerException is { } actual)
        {
            ExceptionDispatchInfo.Capture(actual).Throw();
            throw;
        }
    }

    private static void RequireCleared(object slot)
    {
        foreach (string name in new[]
        {
            ManagedCollectorsNames.Actor,
            ManagedCollectorsNames.Source,
            ManagedCollectorPrestartNames.Reservation
        })
            ManagedCollectorsAccess.Require(ManagedCollectorsAccess.Property(slot, name) is null);
    }
}
