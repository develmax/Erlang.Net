namespace Erlang;

internal sealed partial class RuntimeActorDispatcher
{
    private int nextDriverPortLane422;
    private int driverOwners422;
    private bool[]? driverAuxiliaryYield422;

    internal DriverDispatcherLease AcquireDriverOwner422()
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(retiring, this);
            driverAuxiliaryYield422 ??= new bool[lanes.Length];
            var lease = new DriverDispatcherLease(this);
            driverOwners422 = checked(driverOwners422 + 1);

            return lease;
        }
    }

    internal void ReleaseDriverOwner422()
    {
        lock (gate)
        {
            if (driverOwners422 <= 0) throw new InvalidOperationException(DriverParentWireNames.Invalid);
            driverOwners422--;
            if (driverOwners422 == 0) driverAuxiliaryYield422 = null;
            CompleteIfIdle();
        }
    }

    private bool DriverAuxiliaryMayRun422(RuntimeSchedulerLane lane)
    {
        if (driverAuxiliaryYield422 is null || !driverAuxiliaryYield422[lane.Identity - ProcessSchedulerNames.First]) return true;
        bool guestReady = lane.Online && (lane.Maximum.Count != 0 || lane.High.Count != 0 || lane.Ordinary.Count != 0)
            || retiring && lane.Cleanup.Count != 0;

        return !guestReady;
    }

    private void DriverAuxiliarySelected422(RuntimeSchedulerLane lane, bool auxiliary)
    {
        if (driverAuxiliaryYield422 is not null)
            driverAuxiliaryYield422[lane.Identity - ProcessSchedulerNames.First] = auxiliary;
    }

    // The round-robin fallback can enqueue while every worker is occupied.
    // Under the dispatcher lock, move only unselected driver jobs. An ETS,
    // allocator, microstate or native-resource callback must keep its lane.
    private static bool TryMoveQueuedDriverTurn422(RuntimeSchedulerLane source, RuntimeSchedulerLane destination)
    {
        if (!source.HasRunningWork420 || destination.Auxiliary420.Count != 0)
            return false;
        for (var node = source.Auxiliary420.First; node is not null; node = node.Next)
        {
            if (!node.Value.IsDriverTurn422)
                continue;
            source.Auxiliary420.Remove(node);
            destination.Auxiliary420.AddLast(node);

            return true;
        }

        return false;
    }

    internal Task DispatchDriverPort422(
        ProcessRuntime runtime,
        DriverDispatcherLease owner,
        Func<Task> callback,
        bool portTask = false
    )
    {
        var job = new DriverPortDispatchJob(runtime, callback);
        // Control requests use the same physical dispatch permit, but only
        // serialized work on a registered port contributes a run queue entry.
        var work = new RuntimeSchedulerAuxiliary(job.Execute) { IsDriverTurn422 = true, IsPortTask = portTask };
        lock (gate)
        {
            try
            {
                if (!owner.IsOwnedBy(this)) throw new ObjectDisposedException(nameof(DriverDispatcherLease));
                RuntimeSchedulerLane? chosen = null;
                RuntimeSchedulerLane? fallback = null;
                for (int index = 0; index < lanes.Length; index++)
                {
                    if (nextDriverPortLane422 == lanes.Length) nextDriverPortLane422 = 0;
                    RuntimeSchedulerLane candidate = lanes[nextDriverPortLane422++];
                    if (candidate.Online)
                    {
                        fallback ??= candidate;
                        // Driver turns have no lane affinity. Do not strand an
                        // independent controller behind a blocked native call
                        // while another real normal lane can execute it.
                        if (!candidate.HasRunningWork420 && candidate.Auxiliary420.Count == 0)
                        {
                            chosen = candidate;
                            break;
                        }
                    }
                }
                chosen ??= fallback;
                if (chosen is null) throw new InvalidOperationException(DriverPortDispatchNames.NoOnlineLane);
                chosen.Auxiliary420.AddLast(work.Node);
                StartWorkers();
            }
            catch (Exception failure)
            {
                work.Node.List?.Remove(work.Node);
                job.Abandon();
                work.Fail(failure);
            }
        }

        return work.Completion;
    }
}
