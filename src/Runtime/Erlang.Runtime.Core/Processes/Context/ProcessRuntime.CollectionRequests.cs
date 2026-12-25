namespace Erlang;

public sealed partial class ProcessRuntime
{
    internal void AdmitSignals(ProcessContext owner)
    {
        try
        {
            AdmitSignalsCore(owner);
        }
        finally
        {
            try
            {
                DrainCollectionRequests(owner);
            }
            finally
            {
                DrainMessageQueuePoliciesSynchronously(owner);
            }
        }
    }

    private void ClaimCollectionRequest(ProcessContext target, ProcessGarbageCollectionRequest request)
    {
        lock (gate)
        {
            if (request.State != ProcessCollectionRequestState.Pending || target.Terminated
                || !target.PendingGarbageCollections.Contains(request))
                return;
            request.State = ProcessCollectionRequestState.Ready;
            target.ReadyGarbageCollections.AddLast(request.QueueNode);
        }
    }

    private void DrainCollectionRequests(ProcessContext target)
    {
        // AdmitSignals can also be called by locked Host readers and dirty
        // signal handlers. Those may claim metadata, never collect guest roots.
        if (!RuntimeActorExecutionTurn.IsOwnedBy(target) || System.Threading.Monitor.IsEntered(gate)
            || target.Mailbox.DeferredGateHeld)
            return;
        lock (gate)
        {
            if (target.DrainingGarbageCollections || target.Terminated || IsHaltRequested)
                return;
            target.DrainingGarbageCollections = true;
        }
        try
        {
            while (true)
            {
                ProcessGarbageCollectionRequest request;
                lock (gate)
                {
                    if (target.Terminated || IsHaltRequested || target.ReadyGarbageCollections.First is not { } node)
                        return;
                    target.ReadyGarbageCollections.RemoveFirst();
                    request = node.Value;
                    if (request.State != ProcessCollectionRequestState.Ready)
                        continue;
                    request.State = ProcessCollectionRequestState.Running;
                }
                try
                {
                    CollectAtProcessSafePoint(target, request.Major);
                }
                catch (Exception collectionFailure)
                {
                    try
                    {
                        CompleteCollectionRequest(request, false, true);
                    }
                    catch (Exception replyFailure)
                    {
                        throw new AggregateException(collectionFailure, replyFailure);
                    }
                    throw;
                }
                CompleteCollectionRequest(request, true, true);
            }
        }
        finally
        {
            lock (gate)
                target.DrainingGarbageCollections = false;
        }
    }

    internal bool CollectOnHeapPressure { get; init; }

    internal void CheckBinaryHeap(ProcessContext context)
    {
        if (context.BinaryCollectionPending && context.VmStorageBackingEnabled
            && RuntimeActorExecutionTurn.IsOwnedBy(context) && !context.Mailbox.DeferredGateHeld
            && !System.Threading.Monitor.IsEntered(gate))
            CollectAtProcessSafePoint(context, false);
    }

    internal void CheckBeamHeap(ProcessContext context, ulong requestedWords)
    {
        // Only after applying the instruction's Live operand. The ordinary
        // process collector owns all register, stack, message and native roots.
        if (context.MaximumHeap.Size != 0)
        {
            if (context.VmStorageBackingEnabled && RuntimeActorExecutionTurn.IsOwnedBy(context) &&
                !context.Mailbox.DeferredGateHeld && !System.Threading.Monitor.IsEntered(gate) &&
                context.NeedsBeamCollection(requestedWords))
            {
                CollectAtProcessSafePoint(context, false, requestedWords);
                return;
            }
            CheckMaximumHeap(context);
        }
        if (context.BinaryCollectionPending)
        {
            CheckBinaryHeap(context);
            return;
        }
        bool sharedLimit = context.MaximumHeap is { Size: > 0, Shared: true };
        if ((CollectOnHeapPressure || sharedLimit) && context.VmStorageBackingEnabled
            && (context.TermHeap506.NurseryFull || (sharedLimit &&
                context.TermHeap506.BinaryPressureWords >= context.MaximumHeap.Size))
            && RuntimeActorExecutionTurn.IsOwnedBy(context) && !context.Mailbox.DeferredGateHeld
            && !System.Threading.Monitor.IsEntered(gate))
        {
            CollectAtProcessSafePoint(context, true);
        }
    }

    internal async ValueTask CollectManagedPressure(ProcessContext context, bool major = false, long? copyWords = null)
    {
        if (!RuntimeActorExecutionTurn.IsOwnedBy(context) || context.Mailbox.DeferredGateHeld
            || System.Threading.Monitor.IsEntered(gate))
            return;

        CollectAtProcessSafePoint(context, major);
        var live = context.TermHeap506.AllocationSnapshot567;
        // A managed continuation may know the guest roots at an OTP copy
        // boundary. This affects reductions only. Heap limits use the real sweep.
        long words = copyWords ?? (live.NurseryAllocationWords + live.SurvivorAllocationWords + live.OldAllocationWords);
        await context.ChargeAsync((int)Math.Clamp(words / 10, 1, int.MaxValue));
    }

    private void CollectAtProcessSafePoint(ProcessContext target, bool major, ulong requestedWords = 0)
    {
        if (!RuntimeActorExecutionTurn.IsOwnedBy(target) || System.Threading.Monitor.IsEntered(gate)
            || target.Mailbox.DeferredGateHeld)
            throw new InvalidOperationException(RuntimeActorControlNames.Foreign);
        target.Cancellation.ThrowIfCancellationRequested();
        ThrowIfHalted();
        var plan = target.PlanCollection(major, requestedWords);
        // Notices describe the roots before the sweep, including a failed
        // minor attempt. Shared binary charges still require a committed sweep.
        var limit = target.MaximumHeap;
        Term? beforeSweep = limit is { Size: > 0, Log: true } &&
            (limit.Shared == true || plan.Peak > limit.Size || plan.MinorAttempt > limit.Size ||
                (ulong)target.PhysicalMemory().Total > limit.Size)
            ? target.CollectionDetails(plan.HeapBlocks, plan.OldBlocks, requestedWords != 0).Details : null;
        Term? beforeMinor = beforeSweep is not null && plan.MinorAttempt != 0 && plan.AttemptBlocks != plan.HeapBlocks
            ? target.CollectionDetails(plan.AttemptBlocks, plan.OldBlocks, requestedWords != 0).Details : beforeSweep;
        bool swept = target.CollectManagedGarbage(
            plan.Major,
            selectedMajor =>
        {
            if (target.VmStorageBackingEnabled)
            {
                target.CollectWithPromotion(selectedMajor, plan.NextOld);
                // Guest heap collection remains authoritative. Complete the
                // lifetime of the separately managed legacy interop payloads
                // only after its real register/frame roots have been swept.
                if (ReferenceResources.HasManagedCollectionPayloads)
                    CollectManagedHeap(selectedMajor);
            }
            else
                CollectManagedHeap(selectedMajor); // existing opaque Host backing only
        }
        );
        target.CommitCollectionBudget(swept ? 0 : plan.NextOld);
        if (target.MaximumHeap.Size == 0) return;
        if (plan.MinorAttempt != 0)
            CheckMaximumHeap(target, afterCollection: true, collectionBudget: plan.MinorAttempt, beforeSweep: beforeMinor);
        CheckMaximumHeap(target, afterCollection: true, collectionBudget: plan.Peak, beforeSweep: beforeSweep);
    }

    private void CompleteCollectionRequest(ProcessGarbageCollectionRequest request, bool result, bool sendReply)
    {
        lock (gate)
        {
            if (request.State == ProcessCollectionRequestState.Completed)
                return;
            request.State = ProcessCollectionRequestState.Completed;
            if (request.Target is { } target)
                target.PendingGarbageCollections.Remove(request);
            if (request.QueueNode.List is { } queue)
                queue.Remove(request.QueueNode);
            try
            {
                if (sendReply)
                    ReplyGarbageCollection(request, result, request.Target?.Self);
            }
            finally
            {
                // Only an idempotent metadata retirement latch under R. Actual
                // graph cleanup is independently scheduled by the existing641 owner.
                request.Custody.Close641();
            }
        }
    }

    private void RetireCollectionRequests(ProcessContext target, bool sendReplies)
    {
        // Called under R by both normal termination and immediate VM halt.
        List<Exception>? failures = null;
        while (target.PendingGarbageCollections.Count != 0)
        {
            ProcessGarbageCollectionRequest? request = null;
            foreach (var pending in target.PendingGarbageCollections)
            {
                request = pending;
                break;
            }
            try
            {
                CompleteCollectionRequest(request!, false, sendReplies);
            }
            catch (Exception failure)
            {
                (failures ??= new()).Add(failure);
            }
        }
        target.ReadyGarbageCollections.Clear();
        if (failures is not null)
            throw new AggregateException(failures);
    }
}
