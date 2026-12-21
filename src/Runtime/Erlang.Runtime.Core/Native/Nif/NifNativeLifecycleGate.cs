using System.Runtime.Loader;

namespace Erlang;

internal static class NifNativeLifecycleGate
{
    private static readonly object gate = new();
    private static readonly LinkedList<NifNativeLifecyclePermit> waiting616 = new();
    private static NifNativeLifecyclePermit? active616;
    [ThreadStatic]
    private static bool entered;

    // Read-only real queue state, never an admission authority.
    internal static int WaitingAdmissions616
    {
        get
        {
            lock (gate) return waiting616.Count;
        }
    }

    internal static void RequireDefaultProvider()
    {
        if (!ReferenceEquals(AssemblyLoadContext.GetLoadContext(typeof(NifNativeLifecycleGate).Assembly), AssemblyLoadContext.Default))
            throw new NotSupportedException(NifNativeLifecycleNames.ProviderContext);
    }

    internal static NifActorAdmission<NifNativeLifecyclePermit> AcquireAsync616(CancellationToken cancellation)
        => Acquire616(cancellation, RuntimeActorExecutionTurn.CurrentNifAdmission616);

    internal static NifActorAdmission<NifNativeLifecyclePermit> AcquireHostAsync616()
        => Acquire616(CancellationToken.None, null);

    private static NifActorAdmission<NifNativeLifecyclePermit> Acquire616(
        CancellationToken cancellation,
        ProcessContext? actor
    )
    {
        RequireDefaultProvider();
        if (entered)
            throw new InvalidOperationException(NifNativeLifecycleNames.ReentrantOperation);
        cancellation.ThrowIfCancellationRequested();
        // All ticket/continuation allocation precedes any real grant.
        var permit = new NifNativeLifecyclePermit(cancellation, actor);
        NifActorAdmission<NifNativeLifecyclePermit> admission;
        try
        {
            admission = new(
                permit.Ready616.Task,
                actor,
                permit.Claim616,
                _ => permit.AbandonUnclaimed616()
            );
            permit.Admission616 = admission;
            lock (gate)
            {
                if (permit.State616 != NifNativeLifecyclePermitState.Released)
                {
                    if (active616 is null)
                        Grant616(permit);
                    else
                    {
                        permit.State616 = NifNativeLifecyclePermitState.Queued;
                        waiting616.AddLast(permit.Node616);
                    }
                }
            }
        }
        catch
        {
            permit.Dispose();
            throw;
        }

        return admission;
    }

    internal static NifNativeLifecyclePermit Claim616(NifNativeLifecyclePermit permit)
    {
        lock (gate)
        {
            if (!ReferenceEquals(active616, permit) || permit.State616 != NifNativeLifecyclePermitState.Unclaimed)
                throw new OperationCanceledException(permit.Cancellation616);
            permit.State616 = NifNativeLifecyclePermitState.Granted;

            return permit;
        }
    }

    private static void Grant616(NifNativeLifecyclePermit permit)
    {
        active616 = permit;
        permit.State616 = NifNativeLifecyclePermitState.Unclaimed;
        permit.Ready616.TrySetResult();
    }

    internal static void Cancel616(NifNativeLifecyclePermit permit, CancellationToken cancellation)
    {
        lock (gate)
        {
            if (permit.State616 is not (NifNativeLifecyclePermitState.Created
                or NifNativeLifecyclePermitState.Queued or NifNativeLifecyclePermitState.Unclaimed))
                return; // Claimed custody is never revoked under native code.
            permit.Ready616.TrySetCanceled(cancellation);
            ReleaseUnderGate616(permit);
        }
    }

    internal static void Enter616(NifNativeLifecyclePermit permit)
    {
        if (entered)
            throw new InvalidOperationException(NifNativeLifecycleNames.ReentrantOperation);
        lock (gate)
        {
            if (!ReferenceEquals(active616, permit) || permit.State616 != NifNativeLifecyclePermitState.Granted)
                throw new InvalidOperationException(NifNativeLifecycleNames.ReentrantOperation);
            permit.State616 = NifNativeLifecyclePermitState.Entered;
            entered = true;
        }
    }

    internal static void Exit616(NifNativeLifecyclePermit permit, int thread)
    {
        if (thread != Environment.CurrentManagedThreadId || !entered)
            throw new InvalidOperationException(NifNativeLifecycleNames.ReentrantOperation);
        lock (gate)
        {
            if (!ReferenceEquals(active616, permit) || permit.State616 != NifNativeLifecyclePermitState.Entered)
                throw new InvalidOperationException(NifNativeLifecycleNames.ReentrantOperation);
            permit.State616 = NifNativeLifecyclePermitState.Granted;
            entered = false;
        }
    }

    internal static bool AbandonUnclaimed616(NifNativeLifecyclePermit permit)
    {
        lock (gate)
        {
            if (permit.State616 == NifNativeLifecyclePermitState.Released) return true;
            if (permit.State616 is not (NifNativeLifecyclePermitState.Created
                or NifNativeLifecyclePermitState.Queued or NifNativeLifecyclePermitState.Unclaimed))
                return false;
            ReleaseUnderGate616(permit);

            return true;
        }
    }

    internal static void Release616(NifNativeLifecyclePermit permit)
    {
        lock (gate) ReleaseUnderGate616(permit);
    }

    private static void ReleaseUnderGate616(NifNativeLifecyclePermit permit)
    {
        if (permit.State616 == NifNativeLifecyclePermitState.Entered)
            throw new InvalidOperationException(NifNativeLifecycleNames.ReentrantOperation);
        if (permit.State616 == NifNativeLifecyclePermitState.Released) return;
        if (permit.Node616.List is not null) waiting616.Remove(permit.Node616);
        permit.State616 = NifNativeLifecyclePermitState.Released;
        permit.Ready616.TrySetCanceled();
        if (!ReferenceEquals(active616, permit)) return;
        active616 = null;
        if (waiting616.First is { } next)
        {
            waiting616.RemoveFirst();
            Grant616(next.Value);
        }
    }
}
